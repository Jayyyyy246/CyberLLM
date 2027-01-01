// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.KernelMemory;

namespace CopilotChat.WebApi.Services;

/// <summary>
/// Explicit no-op/guard <see cref="IKernelMemory"/> implementation used when running Chat Copilot
/// with local Ollama chat completion and no supported Kernel Memory embedding provider configured.
/// Read queries return empty results so normal chat works; unsupported write/document/RAG operations
/// fail loudly with <see cref="NotSupportedException"/>.
/// </summary>
public sealed class DisabledKernelMemory : IKernelMemory
{
    private const string DisabledMessage =
        "Kernel Memory is disabled because Chat Copilot is running with local Ollama chat completion " +
        "and no supported Kernel Memory embedding provider (AzureOpenAIEmbedding or OpenAI) is configured.";

    private readonly ILogger<DisabledKernelMemory> _logger;
    private int _loggedSearchWarning;

    /// <summary>
    /// Initializes a new instance of the <see cref="DisabledKernelMemory"/> class.
    /// </summary>
    public DisabledKernelMemory(ILogger<DisabledKernelMemory> logger)
    {
        ArgumentNullException.ThrowIfNull(logger);
        this._logger = logger;
    }

    /// <inheritdoc />
    public Task<string> ImportDocumentAsync(
        Document document,
        string? index = null,
        IEnumerable<string>? steps = null,
        CancellationToken cancellationToken = default)
    {
        throw new NotSupportedException(DisabledMessage);
    }

    /// <inheritdoc />
    public Task<string> ImportDocumentAsync(
        string filePath,
        string? documentId = null,
        TagCollection? tags = null,
        string? index = null,
        IEnumerable<string>? steps = null,
        CancellationToken cancellationToken = default)
    {
        throw new NotSupportedException(DisabledMessage);
    }

    /// <inheritdoc />
    public Task<string> ImportDocumentAsync(
        DocumentUploadRequest uploadRequest,
        CancellationToken cancellationToken = default)
    {
        throw new NotSupportedException(DisabledMessage);
    }

    /// <inheritdoc />
    public Task<string> ImportDocumentAsync(
        Stream content,
        string? fileName = null,
        string? documentId = null,
        TagCollection? tags = null,
        string? index = null,
        IEnumerable<string>? steps = null,
        CancellationToken cancellationToken = default)
    {
        throw new NotSupportedException(DisabledMessage);
    }

    /// <inheritdoc />
    public Task<string> ImportTextAsync(
        string text,
        string? documentId = null,
        TagCollection? tags = null,
        string? index = null,
        IEnumerable<string>? steps = null,
        CancellationToken cancellationToken = default)
    {
        throw new NotSupportedException(DisabledMessage);
    }

    /// <inheritdoc />
    public Task<string> ImportWebPageAsync(
        string url,
        string? documentId = null,
        TagCollection? tags = null,
        string? index = null,
        IEnumerable<string>? steps = null,
        CancellationToken cancellationToken = default)
    {
        throw new NotSupportedException(DisabledMessage);
    }

    /// <inheritdoc />
    public Task<IEnumerable<IndexDetails>> ListIndexesAsync(CancellationToken cancellationToken = default)
    {
        return Task.FromResult<IEnumerable<IndexDetails>>(Array.Empty<IndexDetails>());
    }

    /// <inheritdoc />
    public Task DeleteIndexAsync(string? index = null, CancellationToken cancellationToken = default)
    {
        throw new NotSupportedException(DisabledMessage);
    }

    /// <inheritdoc />
    public Task DeleteDocumentAsync(string documentId, string? index = null, CancellationToken cancellationToken = default)
    {
        throw new NotSupportedException(DisabledMessage);
    }

    /// <inheritdoc />
    public Task<bool> IsDocumentReadyAsync(string documentId, string? index = null, CancellationToken cancellationToken = default)
    {
        throw new NotSupportedException(DisabledMessage);
    }

    /// <inheritdoc />
    public Task<DataPipelineStatus?> GetDocumentStatusAsync(string documentId, string? index = null, CancellationToken cancellationToken = default)
    {
        throw new NotSupportedException(DisabledMessage);
    }

    /// <inheritdoc />
    public Task<SearchResult> SearchAsync(
        string query,
        string? index = null,
        MemoryFilter? filter = null,
        ICollection<MemoryFilter>? filters = null,
        double minRelevance = 0,
        int limit = -1,
        CancellationToken cancellationToken = default)
    {
        if (Interlocked.Exchange(ref this._loggedSearchWarning, 1) == 0)
        {
            this._logger.LogWarning(DisabledMessage + " Memory searches will return empty results.");
        }

        return Task.FromResult(new SearchResult
        {
            Query = query
        });
    }

    /// <inheritdoc />
    public Task<MemoryAnswer> AskAsync(
        string question,
        string? index = null,
        MemoryFilter? filter = null,
        ICollection<MemoryFilter>? filters = null,
        double minRelevance = 0,
        CancellationToken cancellationToken = default)
    {
        throw new NotSupportedException(DisabledMessage);
    }
}
