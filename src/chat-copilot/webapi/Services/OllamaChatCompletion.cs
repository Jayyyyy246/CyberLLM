// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using CopilotChat.WebApi.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.SemanticKernel.AI;
using Microsoft.SemanticKernel.AI.ChatCompletion;
using Microsoft.SemanticKernel.Connectors.AI.OpenAI;
using Microsoft.SemanticKernel.Orchestration;

namespace CopilotChat.WebApi.Services;

/// <summary>
/// Semantic Kernel 1.0.0-beta8 <see cref="IChatCompletion"/> adapter for a locally hosted Ollama server.
/// Uses Ollama's native <c>/api/chat</c> endpoint (no external API key required).
/// </summary>
public sealed class OllamaChatCompletion : IChatCompletion
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private readonly Uri _chatEndpoint;
    private readonly string _model;
    private readonly HttpClient _httpClient;
    private readonly ILogger<OllamaChatCompletion> _logger;
    private readonly Dictionary<string, string> _attributes;

    /// <summary>
    /// Initializes a new instance of the <see cref="OllamaChatCompletion"/> class.
    /// </summary>
    /// <param name="options">Ollama endpoint and model options.</param>
    /// <param name="httpClient">HTTP client used to call the local Ollama server.</param>
    /// <param name="loggerFactory">Optional logger factory.</param>
    public OllamaChatCompletion(
        OllamaOptions options,
        HttpClient httpClient,
        ILoggerFactory? loggerFactory = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(httpClient);

        if (string.IsNullOrWhiteSpace(options.Endpoint))
        {
            throw new ArgumentException("Ollama endpoint must not be empty.", nameof(options));
        }

        if (string.IsNullOrWhiteSpace(options.TextModel))
        {
            throw new ArgumentException("Ollama text model must not be empty.", nameof(options));
        }

        string baseUrl = options.Endpoint.TrimEnd('/');
        this._chatEndpoint = new Uri($"{baseUrl}/api/chat");
        this._model = options.TextModel.Trim();
        this._httpClient = httpClient;

        if (options.TimeoutInSeconds > 0)
        {
            this._httpClient.Timeout = TimeSpan.FromSeconds(options.TimeoutInSeconds);
        }

        this._logger = loggerFactory?.CreateLogger<OllamaChatCompletion>() ?? NullLogger<OllamaChatCompletion>.Instance;
        this._attributes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "ModelId", this._model },
            { "Endpoint", baseUrl }
        };
    }

    /// <inheritdoc />
    public IReadOnlyDictionary<string, string> Attributes => this._attributes;

    /// <inheritdoc />
    public ChatHistory CreateNewChat(string? instructions = null)
    {
        var history = new ChatHistory();
        if (!string.IsNullOrWhiteSpace(instructions))
        {
            history.AddSystemMessage(instructions);
        }

        return history;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<IChatResult>> GetChatCompletionsAsync(
        ChatHistory chat,
        AIRequestSettings? requestSettings = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(chat);

        OllamaChatRequest payload = this.BuildRequest(chat, requestSettings, stream: false);
        string json = JsonSerializer.Serialize(payload, SerializerOptions);

        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        using var request = new HttpRequestMessage(HttpMethod.Post, this._chatEndpoint)
        {
            Content = content
        };

        this._logger.LogDebug("Sending non-streaming chat completion request to Ollama ({Endpoint}) with model {Model}.", this._chatEndpoint, this._model);

        using HttpResponseMessage response = await this._httpClient
            .SendAsync(request, HttpCompletionOption.ResponseContentRead, cancellationToken)
            .ConfigureAwait(false);

        string responseBody = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException($"Ollama /api/chat failed with status {(int)response.StatusCode} ({response.ReasonPhrase}): {responseBody}");
        }

        OllamaChatResponse? result = JsonSerializer.Deserialize<OllamaChatResponse>(responseBody, SerializerOptions);
        string replyContent = result?.Message?.Content ?? string.Empty;
        string replyRole = result?.Message?.Role ?? "assistant";

        var chatMessage = new ChatMessage(ToAuthorRole(replyRole), replyContent);
        return new IChatResult[] { new OllamaChatResult(chatMessage, result ?? new OllamaChatResponse()) };
    }

    /// <inheritdoc />
    public async IAsyncEnumerable<IChatStreamingResult> GetStreamingChatCompletionsAsync(
        ChatHistory chat,
        AIRequestSettings? requestSettings = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(chat);

        OllamaChatRequest payload = this.BuildRequest(chat, requestSettings, stream: true);
        string json = JsonSerializer.Serialize(payload, SerializerOptions);

        await Task.Yield();

        yield return new OllamaChatStreamingResult(
            this._httpClient,
            this._chatEndpoint,
            json,
            this._model,
            this._logger,
            cancellationToken);
    }

    private OllamaChatRequest BuildRequest(ChatHistory chat, AIRequestSettings? requestSettings, bool stream)
    {
        string model = !string.IsNullOrWhiteSpace(requestSettings?.ModelId)
            ? requestSettings!.ModelId!
            : this._model;

        var messages = chat
            .Select(m => new OllamaMessage
            {
                Role = ToOllamaRole(m.Role),
                Content = m.Content ?? string.Empty
            })
            .ToList();

        OllamaRequestOptions? options = null;
        if (requestSettings is OpenAIRequestSettings openAiSettings)
        {
            options = new OllamaRequestOptions
            {
                Temperature = openAiSettings.Temperature,
                TopP = openAiSettings.TopP,
                NumPredict = openAiSettings.MaxTokens > 0 ? openAiSettings.MaxTokens : null,
                Stop = openAiSettings.StopSequences != null && openAiSettings.StopSequences.Count > 0
                    ? openAiSettings.StopSequences.ToList()
                    : null
            };
        }

        return new OllamaChatRequest
        {
            Model = model,
            Messages = messages,
            Stream = stream,
            Options = options
        };
    }

    private static string ToOllamaRole(AuthorRole role)
    {
        if (role == AuthorRole.System)
        {
            return "system";
        }

        if (role == AuthorRole.Assistant)
        {
            return "assistant";
        }

        if (role == AuthorRole.Tool || role == AuthorRole.Function)
        {
            return "tool";
        }

        return "user";
    }

    private static AuthorRole ToAuthorRole(string? role)
    {
        if (string.Equals(role, "system", StringComparison.OrdinalIgnoreCase))
        {
            return AuthorRole.System;
        }

        if (string.Equals(role, "user", StringComparison.OrdinalIgnoreCase))
        {
            return AuthorRole.User;
        }

        if (string.Equals(role, "tool", StringComparison.OrdinalIgnoreCase))
        {
            return AuthorRole.Tool;
        }

        return AuthorRole.Assistant;
    }

    private sealed class OllamaChatResult : IChatResult
    {
        private readonly ChatMessage _message;

        public OllamaChatResult(ChatMessage message, object rawResult)
        {
            this._message = message;
            this.ModelResult = new ModelResult(rawResult);
        }

        public ModelResult ModelResult { get; }

        public Task<ChatMessage> GetChatMessageAsync(CancellationToken cancellationToken = default)
        {
            return Task.FromResult(this._message);
        }
    }

    private sealed class OllamaChatStreamingResult : IChatStreamingResult
    {
        private readonly HttpClient _httpClient;
        private readonly Uri _chatEndpoint;
        private readonly string _requestJson;
        private readonly string _model;
        private readonly ILogger _logger;
        private readonly CancellationToken _defaultCancellationToken;

        public OllamaChatStreamingResult(
            HttpClient httpClient,
            Uri chatEndpoint,
            string requestJson,
            string model,
            ILogger logger,
            CancellationToken defaultCancellationToken)
        {
            this._httpClient = httpClient;
            this._chatEndpoint = chatEndpoint;
            this._requestJson = requestJson;
            this._model = model;
            this._logger = logger;
            this._defaultCancellationToken = defaultCancellationToken;
            this.ModelResult = new ModelResult(new { model });
        }

        public ModelResult ModelResult { get; }

        public async IAsyncEnumerable<ChatMessage> GetStreamingChatMessageAsync(
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(this._defaultCancellationToken, cancellationToken);
            CancellationToken effectiveToken = linkedCts.Token;

            using var content = new StringContent(this._requestJson, Encoding.UTF8, "application/json");
            using var request = new HttpRequestMessage(HttpMethod.Post, this._chatEndpoint)
            {
                Content = content
            };

            this._logger.LogDebug("Sending streaming chat completion request to Ollama ({Endpoint}) with model {Model}.", this._chatEndpoint, this._model);

            using HttpResponseMessage response = await this._httpClient
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, effectiveToken)
                .ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                string errorBody = await response.Content.ReadAsStringAsync(effectiveToken).ConfigureAwait(false);
                throw new HttpRequestException($"Ollama streaming /api/chat failed with status {(int)response.StatusCode} ({response.ReasonPhrase}): {errorBody}");
            }

            using Stream stream = await response.Content.ReadAsStreamAsync(effectiveToken).ConfigureAwait(false);
            using var reader = new StreamReader(stream, Encoding.UTF8);

            while (!effectiveToken.IsCancellationRequested)
            {
                string? line = await reader.ReadLineAsync().ConfigureAwait(false);
                if (line is null)
                {
                    break;
                }

                if (string.IsNullOrWhiteSpace(line))
                {
                    continue;
                }

                OllamaChatResponse? chunk = JsonSerializer.Deserialize<OllamaChatResponse>(line, SerializerOptions);
                if (chunk?.Message != null && !string.IsNullOrEmpty(chunk.Message.Content))
                {
                    yield return new ChatMessage(ToAuthorRole(chunk.Message.Role), chunk.Message.Content);
                }

                if (chunk?.Done == true)
                {
                    break;
                }
            }
        }
    }

    private sealed class OllamaChatRequest
    {
        public string Model { get; set; } = string.Empty;

        public List<OllamaMessage> Messages { get; set; } = new();

        public bool Stream { get; set; }

        public OllamaRequestOptions? Options { get; set; }
    }

    private sealed class OllamaMessage
    {
        public string Role { get; set; } = string.Empty;

        public string Content { get; set; } = string.Empty;
    }

    private sealed class OllamaRequestOptions
    {
        public double? Temperature { get; set; }

        [JsonPropertyName("top_p")]
        public double? TopP { get; set; }

        [JsonPropertyName("num_predict")]
        public int? NumPredict { get; set; }

        public List<string>? Stop { get; set; }
    }

    private sealed class OllamaChatResponse
    {
        public string? Model { get; set; }

        public OllamaMessage? Message { get; set; }

        public bool Done { get; set; }
    }
}
