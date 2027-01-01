// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

namespace CopilotChat.WebApi.Options;

/// <summary>
/// Configuration options for a locally hosted Ollama chat completion service.
/// </summary>
public sealed class OllamaOptions
{
    /// <summary>
    /// Configuration section path under KernelMemory services.
    /// </summary>
    public const string SectionPath = "KernelMemory:Services:Ollama";

    /// <summary>
    /// Base URL for the local Ollama HTTP API.
    /// </summary>
    public string Endpoint { get; set; } = "http://localhost:11434";

    /// <summary>
    /// Name of the Ollama chat model to invoke.
    /// </summary>
    public string TextModel { get; set; } = "qwen2.5:3b";

    /// <summary>
    /// HTTP request timeout in seconds for Ollama calls.
    /// </summary>
    public int TimeoutInSeconds { get; set; } = 120;
}
