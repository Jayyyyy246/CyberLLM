// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System.Threading;
using System.Threading.Tasks;

namespace CopilotChat.WebApi.Services.MemoryMigration;

/// <summary>
/// <see cref="IChatMigrationMonitor"/> used when Kernel Memory and embeddings are disabled
/// (for example, local Ollama chat-only mode). Avoids initializing legacy migration memory
/// and truthfully reports that no memory migration is active.
/// </summary>
public sealed class DisabledChatMigrationMonitor : IChatMigrationMonitor
{
    /// <inheritdoc />
    public Task<ChatMigrationStatus> GetCurrentStatusAsync(CancellationToken cancellationToken = default)
    {
        return Task.FromResult(ChatMigrationStatus.None);
    }
}
