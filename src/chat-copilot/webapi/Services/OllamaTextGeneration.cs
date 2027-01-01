// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using CopilotChat.WebApi.Options;
using Microsoft.Extensions.Logging;
using Microsoft.KernelMemory.AI;
using Microsoft.SemanticKernel.AI.ChatCompletion;
using Microsoft.SemanticKernel.Connectors.AI.OpenAI;

namespace CopilotChat.WebApi.Services;

/// <summary>
/// Kernel Memory <see cref="ITextGeneration"/> adapter backed by the local <see cref="OllamaChatCompletion"/> service.
/// Required by <c>KernelMemoryBuilder.Build()</c> in Kernel Memory 0.10 when using custom embeddings.
/// </summary>
public sealed class OllamaTextGeneration : ITextGeneration
{
    private readonly OllamaChatCompletion _chatCompletion;

    /// <summary>
    /// Initializes a new instance of the <see cref="OllamaTextGeneration"/> class.
    /// </summary>
    public OllamaTextGeneration(OllamaChatCompletion chatCompletion)
    {
        ArgumentNullException.ThrowIfNull(chatCompletion);
        this._chatCompletion = chatCompletion;
    }

    /// <inheritdoc />
    public async IAsyncEnumerable<string> GenerateTextAsync(
        string prompt,
        TextGenerationOptions options,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(prompt);

        var chat = this._chatCompletion.CreateNewChat();
        chat.AddUserMessage(prompt);

        var requestSettings = new OpenAIRequestSettings
        {
            MaxTokens = options?.MaxTokens,
            Temperature = options?.Temperature ?? 0.0,
            TopP = options?.TopP ?? 1.0,
            FrequencyPenalty = options?.FrequencyPenalty ?? 0.0,
            PresencePenalty = options?.PresencePenalty ?? 0.0,
            StopSequences = options?.StopSequences ?? Array.Empty<string>()
        };

        await foreach (IChatStreamingResult result in this._chatCompletion
            .GetStreamingChatCompletionsAsync(chat, requestSettings, cancellationToken)
            .ConfigureAwait(false))
        {
            await foreach (ChatMessage chunk in result
                .GetStreamingChatMessageAsync(cancellationToken)
                .ConfigureAwait(false))
            {
                if (!string.IsNullOrEmpty(chunk.Content))
                {
                    yield return chunk.Content;
                }
            }
        }
    }
}
