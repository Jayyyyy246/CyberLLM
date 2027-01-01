// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using CopilotChat.WebApi.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.SemanticKernel.AI.Embeddings;

namespace CopilotChat.WebApi.Services;

/// <summary>
/// Semantic Kernel 1.0.0-beta8 <see cref="ITextEmbeddingGeneration"/> adapter for a locally hosted Ollama server.
/// Uses Ollama's native <c>POST /api/embed</c> endpoint (no external API key required).
/// </summary>
public sealed class OllamaTextEmbeddingGeneration : ITextEmbeddingGeneration
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private readonly Uri _embedEndpoint;
    private readonly string _model;
    private readonly int _expectedDimensions;
    private readonly HttpClient _httpClient;
    private readonly ILogger<OllamaTextEmbeddingGeneration> _logger;
    private readonly Dictionary<string, string> _attributes;

    /// <summary>
    /// Initializes a new instance of the <see cref="OllamaTextEmbeddingGeneration"/> class.
    /// </summary>
    /// <param name="options">Ollama embedding endpoint, model, and dimension options.</param>
    /// <param name="httpClient">HTTP client used to call the local Ollama server.</param>
    /// <param name="loggerFactory">Optional logger factory.</param>
    public OllamaTextEmbeddingGeneration(
        OllamaEmbeddingOptions options,
        HttpClient httpClient,
        ILoggerFactory? loggerFactory = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(httpClient);

        if (string.IsNullOrWhiteSpace(options.Endpoint))
        {
            throw new ArgumentException("Ollama embedding endpoint must not be empty.", nameof(options));
        }

        if (string.IsNullOrWhiteSpace(options.EmbeddingModel))
        {
            throw new ArgumentException("Ollama embedding model must not be empty.", nameof(options));
        }

        if (options.Dimensions <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "Ollama embedding dimensions must be positive.");
        }

        string baseUrl = options.Endpoint.TrimEnd('/');
        this._embedEndpoint = new Uri($"{baseUrl}/api/embed");
        this._model = options.EmbeddingModel.Trim();
        this._expectedDimensions = options.Dimensions;
        this._httpClient = httpClient;

        if (options.TimeoutInSeconds > 0)
        {
            this._httpClient.Timeout = TimeSpan.FromSeconds(options.TimeoutInSeconds);
        }

        this._logger = loggerFactory?.CreateLogger<OllamaTextEmbeddingGeneration>() ?? NullLogger<OllamaTextEmbeddingGeneration>.Instance;
        this._attributes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "ModelId", this._model },
            { "Endpoint", baseUrl },
            { "Dimensions", this._expectedDimensions.ToString(System.Globalization.CultureInfo.InvariantCulture) }
        };
    }

    /// <inheritdoc />
    public IReadOnlyDictionary<string, string> Attributes => this._attributes;

    /// <inheritdoc />
    public async Task<IList<ReadOnlyMemory<float>>> GenerateEmbeddingsAsync(
        IList<string> data,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(data);

        if (data.Count == 0)
        {
            return Array.Empty<ReadOnlyMemory<float>>();
        }

        var payload = new OllamaEmbedRequest
        {
            Model = this._model,
            Input = data.ToList()
        };

        string json = JsonSerializer.Serialize(payload, SerializerOptions);

        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        using var request = new HttpRequestMessage(HttpMethod.Post, this._embedEndpoint)
        {
            Content = content
        };

        this._logger.LogDebug(
            "Sending embedding request for {Count} input(s) to Ollama ({Endpoint}) with model {Model}.",
            data.Count,
            this._embedEndpoint,
            this._model);

        using HttpResponseMessage response = await this._httpClient
            .SendAsync(request, HttpCompletionOption.ResponseContentRead, cancellationToken)
            .ConfigureAwait(false);

        string responseBody = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException(
                $"Ollama /api/embed failed with status {(int)response.StatusCode} ({response.ReasonPhrase}): {responseBody}");
        }

        OllamaEmbedResponse? result = JsonSerializer.Deserialize<OllamaEmbedResponse>(responseBody, SerializerOptions);
        if (result?.Embeddings is null || result.Embeddings.Count != data.Count)
        {
            int actualCount = result?.Embeddings?.Count ?? 0;
            throw new InvalidOperationException(
                $"Ollama /api/embed returned {actualCount} embedding(s), expected {data.Count}.");
        }

        var vectors = new List<ReadOnlyMemory<float>>(result.Embeddings.Count);
        for (int i = 0; i < result.Embeddings.Count; i++)
        {
            float[] vector = result.Embeddings[i];
            if (vector is null || vector.Length != this._expectedDimensions)
            {
                int actualDim = vector?.Length ?? 0;
                throw new InvalidOperationException(
                    $"Ollama /api/embed returned dimension {actualDim} at index {i}, expected {this._expectedDimensions}.");
            }

            vectors.Add(new ReadOnlyMemory<float>(vector));
        }

        return vectors;
    }

    private sealed class OllamaEmbedRequest
    {
        public string Model { get; set; } = string.Empty;

        public List<string> Input { get; set; } = new();
    }

#pragma warning disable CA1812 // Instantiated via System.Text.Json deserialization
    private sealed class OllamaEmbedResponse
    {
        public string? Model { get; set; }

        public List<float[]>? Embeddings { get; set; }
    }
#pragma warning restore CA1812
}
