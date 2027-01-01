// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using CopilotChat.Shared;
using CopilotChat.WebApi.Models.Storage;
using CopilotChat.WebApi.Options;
using CopilotChat.WebApi.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.KernelMemory;
using Microsoft.KernelMemory.ContentStorage.DevTools;
using Microsoft.KernelMemory.MemoryStorage.DevTools;

namespace CopilotChat.WebApi.Extensions;

/// <summary>
/// Extension methods for <see cref="IKernelMemory"/> and service registration.
/// </summary>
internal static class ISemanticMemoryClientExtensions
{
    private static readonly List<string> pipelineSteps = new() { "extract", "partition", "gen_embeddings", "save_embeddings" };

    /// <summary>
    /// Inject <see cref="IKernelMemory"/>.
    /// </summary>
    public static void AddSemanticMemoryServices(this WebApplicationBuilder appBuilder)
    {
        var serviceProvider = appBuilder.Services.BuildServiceProvider();

        var memoryConfig = serviceProvider.GetRequiredService<IOptions<KernelMemoryConfig>>().Value;

        if (ShouldDisableKernelMemory(memoryConfig, appBuilder.Configuration))
        {
            var logger = serviceProvider.GetRequiredService<ILogger<DisabledKernelMemory>>();
            logger.LogWarning(
                "Chat Copilot is running with local Ollama chat completion and no supported Kernel Memory " +
                "embedding/text provider configured. Registering DisabledKernelMemory (memory search returns empty; " +
                "document ingestion, delete, and AskAsync throw NotSupportedException).");

            appBuilder.Services.AddSingleton(sp => new DocumentTypeProvider(false));
            appBuilder.Services.AddSingleton<IKernelMemory>(sp => new DisabledKernelMemory(sp.GetRequiredService<ILogger<DisabledKernelMemory>>()));
            return;
        }

        var ocrType = memoryConfig.ImageOcrType;
        var hasOcr = !string.IsNullOrWhiteSpace(ocrType) && !ocrType.Equals(MemoryConfiguration.NoneType, StringComparison.OrdinalIgnoreCase);

        var pipelineType = memoryConfig.DataIngestion.OrchestrationType;
        var isDistributed = pipelineType.Equals(MemoryConfiguration.OrchestrationTypeDistributed, StringComparison.OrdinalIgnoreCase);

        appBuilder.Services.AddSingleton(sp => new DocumentTypeProvider(hasOcr));

        var memoryBuilder = new KernelMemoryBuilder(appBuilder.Services);

        if (isDistributed)
        {
            memoryBuilder.WithoutDefaultHandlers();
        }
        else
        {
            if (hasOcr)
            {
                memoryBuilder.WithCustomOcr(serviceProvider, appBuilder.Configuration);
            }
        }

        IKernelMemory memory;
        if (IsOllamaEmbeddingEnabled(memoryConfig))
        {
            var ollamaEmbeddingOptions = appBuilder.Configuration
                .GetSection(OllamaEmbeddingOptions.SectionPath)
                .Get<OllamaEmbeddingOptions>() ?? new OllamaEmbeddingOptions();

            appBuilder.Services.AddHttpClient();
            var httpClientFactory = appBuilder.Services.BuildServiceProvider().GetRequiredService<IHttpClientFactory>();
            var loggerFactory = serviceProvider.GetRequiredService<ILoggerFactory>();
            var logger = loggerFactory.CreateLogger<OllamaTextEmbeddingGeneration>();

            logger.LogInformation(
                "Configuring Kernel Memory with local Ollama embeddings ({Model}, {Dimensions} dims) at {Endpoint} and SimpleVectorDb.",
                ollamaEmbeddingOptions.EmbeddingModel,
                ollamaEmbeddingOptions.Dimensions,
                ollamaEmbeddingOptions.Endpoint);

            var ollamaChatOptions = appBuilder.Configuration
                .GetSection(OllamaOptions.SectionPath)
                .Get<OllamaOptions>() ?? new OllamaOptions();

#pragma warning disable CA2000 // Ownership managed by IHttpClientFactory
            var ollamaEmbeddingService = new OllamaTextEmbeddingGeneration(
                ollamaEmbeddingOptions,
                httpClientFactory.CreateClient(),
                loggerFactory);
            var ollamaTextGenerator = new OllamaTextGeneration(
                new OllamaChatCompletion(
                    ollamaChatOptions,
                    httpClientFactory.CreateClient(),
                    loggerFactory));
#pragma warning restore CA2000

            var fileStorageConfig = memoryConfig.GetServiceConfig<SimpleFileStorageConfig>(appBuilder.Configuration, "SimpleFileStorage")
                ?? new SimpleFileStorageConfig();
            var vectorDbConfig = memoryConfig.GetServiceConfig<SimpleVectorDbConfig>(appBuilder.Configuration, "SimpleVectorDb")
                ?? new SimpleVectorDbConfig();

            memoryBuilder
                .WithSimpleFileStorage(fileStorageConfig)
                .WithSimpleVectorDb(vectorDbConfig)
                .WithCustomEmbeddingGeneration(ollamaEmbeddingService)
                .WithCustomTextGeneration(ollamaTextGenerator);

            memory = memoryBuilder.Build();
        }
        else
        {
            memory = memoryBuilder.FromConfiguration(
                memoryConfig,
                appBuilder.Configuration
            ).Build();
        }

        appBuilder.Services.AddSingleton(memory);
    }

    /// <summary>
    /// Returns true when local Ollama embeddings are explicitly selected via
    /// <c>KernelMemory:Retrieval:EmbeddingGeneratorType = "Ollama"</c>.
    /// </summary>
    internal static bool IsOllamaEmbeddingEnabled(KernelMemoryConfig memoryConfig)
    {
        string embeddingType = memoryConfig.Retrieval?.EmbeddingGeneratorType ?? string.Empty;
        return embeddingType.Equals("Ollama", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Determines whether Kernel Memory should be disabled because Chat Copilot is using local Ollama
    /// chat completion without a separately configured, supported embedding provider
    /// (or because embeddings are explicitly disabled with <c>None</c>).
    /// </summary>
    internal static bool ShouldDisableKernelMemory(KernelMemoryConfig memoryConfig, IConfiguration configuration)
    {
        if (IsOllamaEmbeddingEnabled(memoryConfig))
        {
            return false;
        }

        string embeddingType = memoryConfig.Retrieval?.EmbeddingGeneratorType ?? string.Empty;

        if (embeddingType.Equals("None", StringComparison.OrdinalIgnoreCase) ||
            embeddingType.Equals("Disabled", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (!string.Equals(memoryConfig.TextGeneratorType, "Ollama", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return !HasValidEmbeddingCredentials(memoryConfig, configuration, embeddingType);
    }

    private static bool HasValidEmbeddingCredentials(
        KernelMemoryConfig memoryConfig,
        IConfiguration configuration,
        string embeddingType)
    {
        try
        {
            if (embeddingType.Equals("AzureOpenAI", StringComparison.OrdinalIgnoreCase) ||
                embeddingType.Equals("AzureOpenAIEmbedding", StringComparison.OrdinalIgnoreCase))
            {
                var azureConfig = memoryConfig.GetServiceConfig<AzureOpenAIConfig>(configuration, "AzureOpenAIEmbedding");
                return !string.IsNullOrWhiteSpace(azureConfig.Endpoint) &&
                       !string.IsNullOrWhiteSpace(azureConfig.APIKey);
            }

            if (embeddingType.Equals("OpenAI", StringComparison.OrdinalIgnoreCase))
            {
                var openAiConfig = memoryConfig.GetServiceConfig<OpenAIConfig>(configuration, "OpenAI");
                return !string.IsNullOrWhiteSpace(openAiConfig.APIKey);
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
        {
            return false;
        }

        return false;
    }

    public static Task<SearchResult> SearchMemoryAsync(
        this IKernelMemory memoryClient,
        string indexName,
        string query,
        float relevanceThreshold,
        string chatId,
        string? memoryName = null,
        string? category = null,
        CancellationToken cancellationToken = default)
    {
        return memoryClient.SearchMemoryAsync(indexName, query, relevanceThreshold, resultCount: -1, chatId, memoryName, category, cancellationToken);
    }

    public static async Task<SearchResult> SearchMemoryAsync(
        this IKernelMemory memoryClient,
        string indexName,
        string query,
        float relevanceThreshold,
        int resultCount,
        string chatId,
        string? memoryName = null,
        string? category = null,
        CancellationToken cancellationToken = default)
    {
        var filter = new MemoryFilter();

        filter.ByTag(MemoryTags.TagChatId, chatId);

        if (!string.IsNullOrWhiteSpace(memoryName))
        {
            filter.ByTag(MemoryTags.TagMemory, memoryName);
        }

        if (!string.IsNullOrWhiteSpace(category))
        {
            filter.ByTag("category", category);
        }

        var searchResult =
            await memoryClient.SearchAsync(
                query,
                indexName,
                filter,
                null,
                relevanceThreshold,
                resultCount,
                cancellationToken);

        return searchResult;
    }

    public static async Task StoreDocumentAsync(
        this IKernelMemory memoryClient,
        string indexName,
        string documentId,
        string chatId,
        string memoryName,
        string fileName,
        Stream fileContent,
        string? category = null,
        CancellationToken cancellationToken = default)
    {
        var uploadRequest =
            new DocumentUploadRequest
            {
                DocumentId = documentId,
                Files = new List<DocumentUploadRequest.UploadedFile> { new(fileName, fileContent) },
                Index = indexName,
                Steps = pipelineSteps,
            };

        uploadRequest.Tags.Add(MemoryTags.TagChatId, chatId);
        uploadRequest.Tags.Add(MemoryTags.TagMemory, memoryName);
        if (!string.IsNullOrWhiteSpace(category))
        {
            uploadRequest.Tags.Add("category", category);
        }

        await memoryClient.ImportDocumentAsync(uploadRequest, cancellationToken);
    }

    public static Task StoreMemoryAsync(
        this IKernelMemory memoryClient,
        string indexName,
        string chatId,
        string memoryName,
        string memory,
        CancellationToken cancellationToken = default)
    {
        return memoryClient.StoreMemoryAsync(indexName, chatId, memoryName, memoryId: Guid.NewGuid().ToString(), memory, cancellationToken);
    }

    public static async Task StoreMemoryAsync(
        this IKernelMemory memoryClient,
        string indexName,
        string chatId,
        string memoryName,
        string memoryId,
        string memory,
        CancellationToken cancellationToken = default)
    {
        using var stream = new MemoryStream();
        using var writer = new StreamWriter(stream);
        await writer.WriteAsync(memory);
        await writer.FlushAsync();
        stream.Position = 0;

        var uploadRequest = new DocumentUploadRequest
        {
            DocumentId = memoryId,
            Index = indexName,
            Files =
                new()
                {
                    // Document file name not relevant, but required.
                    new DocumentUploadRequest.UploadedFile("memory.txt", stream)
                },
            Steps = pipelineSteps,
        };

        uploadRequest.Tags.Add(MemoryTags.TagChatId, chatId);
        uploadRequest.Tags.Add(MemoryTags.TagMemory, memoryName);

        await memoryClient.ImportDocumentAsync(uploadRequest, cancellationToken);
    }

    public static async Task RemoveChatMemoriesAsync(
        this IKernelMemory memoryClient,
        string indexName,
        string chatId,
        CancellationToken cancellationToken = default)
    {
        var memories = await memoryClient.SearchMemoryAsync(indexName, "*", 0.0F, chatId, cancellationToken: cancellationToken);
        var documentIds = memories.Results.Select(memory => memory.Link.Split('/').First()).Distinct().ToArray();
        var tasks = documentIds.Select(documentId => memoryClient.DeleteDocumentAsync(documentId, indexName, cancellationToken)).ToArray();

        Task.WaitAll(tasks, cancellationToken);
    }
}
