// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

namespace CopilotChat.WebApi.Options;

/// <summary>
/// Configuration options for a locally hosted Ollama embedding generation service.
/// Configured independently from chat completion (<see cref="OllamaOptions"/>).
/// </summary>
public sealed class OllamaEmbeddingOptions
{
    /// <summary>
    /// Configuration section path under KernelMemory services.
    /// </summary>
    public const string SectionPath = "KernelMemory:Services:OllamaEmbedding";

    /// <summary>
    /// Base URL for the local Ollama HTTP API.
    /// </summary>
    public string Endpoint { get; set; } = "http://localhost:11434";

    /// <summary>
    /// Name of the Ollama embedding model to invoke.
    /// </summary>
    public string EmbeddingModel { get; set; } = "nomic-embed-text";

    /// <summary>
    /// Expected vector dimension returned by the embedding model.
    /// </summary>
    public int Dimensions { get; set; } = 768;

    /// <summary>
    /// HTTP request timeout in seconds for Ollama embedding calls.
    /// </summary>
    public int TimeoutInSeconds { get; set; } = 120;
}
