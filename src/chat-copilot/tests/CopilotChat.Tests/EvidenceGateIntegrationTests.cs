// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using CopilotChat.WebApi.Hubs;
using CopilotChat.WebApi.Models.Storage;
using CopilotChat.WebApi.Options;
using CopilotChat.WebApi.Plugins.Chat;
using CopilotChat.WebApi.Services;
using CopilotChat.WebApi.Storage;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.KernelMemory;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.AI;
using Microsoft.SemanticKernel.AI.ChatCompletion;
using Microsoft.SemanticKernel.Plugins.Core;
using Xunit;
using MsOptions = Microsoft.Extensions.Options.Options;

namespace CopilotChat.Tests;

[Trait("Category", "Unit")]
public sealed class EvidenceGateIntegrationTests
{
    [Fact]
    public async Task ChatPlugin_StrictEvidenceGate_BlocksLlm_DeliversAndPersistsRefusalWithoutCitations()
    {
        var spyChat = new SpyChatCompletion();
        var kernel = new KernelBuilder()
            .WithDefaultAIService<IChatCompletion>(spyChat)
            .Build();
        kernel.ImportFunctions(new TimePlugin(), nameof(TimePlugin));

        using var memoryCache = new MemoryCache(new MemoryCacheOptions());
        var sessionRepo = new ChatSessionRepository(new VolatileContext<ChatSession>(), memoryCache);
        var messageRepo = new ChatMessageRepository(new VolatileContext<CopilotChatMessage>(), memoryCache);

        var session = new ChatSession("Strict KB Test", "Cybersecurity KB assistant.");
        await sessionRepo.CreateAsync(session);

        var capturingHub = new CapturingHubContext();
        var promptOptions = new PromptsOptions
        {
            CompletionTokenLimit = 4096,
            ResponseTokenLimit = 1024,
            KnowledgeCutoffDate = "2024-01-01",
            InitialBotMessage = "Hello",
            SystemDescription = "Cybersecurity KB assistant.",
            SystemResponse = "Answer accurately.",
            ProposedPlanBotMessage = "Plan: {{$planFunctions}}",
            PlanResultsDescription = "Plan results",
            StepwisePlannerSupplement = "Stepwise",
            SystemIntent = "Rewrite intent",
            SystemIntentContinuation = "Intent:",
            SystemAudience = "Audience",
            SystemAudienceContinuation = "Audience:",
            MemoryIndexName = "chatmemory",
            DocumentMemoryName = "DocumentMemory",
            SystemCognitive = "Cognitive",
            MemoryFormat = "{}",
            MemoryAntiHallucination = "None",
            MemoryContinuation = "None",
            LongTermMemoryName = "LongTermMemory",
            LongTermMemoryExtraction = "LTM",
            WorkingMemoryName = "WorkingMemory",
            WorkingMemoryExtraction = "WM",
            DocumentMemoryMinRelevance = 0.55f,
            DocumentMemoryMaxResults = 3,
            EnableEvidenceGate = true,
            InsufficientEvidenceMessage = EvidenceGate.DefaultInsufficientEvidenceMessage
        };

        var challengeOptions = MsOptions.Create(new ChallengeOptions { Name = "Test", Description = "Test" });
        var docOptions = MsOptions.Create(new DocumentMemoryOptions());
        var planner = new CopilotChatPlanner(kernel, new PlannerOptions(), NullLogger<CopilotChatPlanner>.Instance);
        var telemetry = new NoOpPrometheusTelemetryService();
        var scorer = new Scorer(challengeOptions, NullLogger<Scorer>.Instance, telemetry, null!, null!);
        var plugin = new ChatPlugin(
            kernel,
            new EmptySearchKernelMemory(),
            messageRepo,
            sessionRepo,
            capturingHub,
            MsOptions.Create(promptOptions),
            docOptions,
            challengeOptions,
            planner,
            scorer,
            NullLogger<ChatPlugin>.Instance,
            new PassthroughSanitizationService(),
            telemetry,
            new NoOpRagService());

        var context = kernel.CreateNewContext();
        context.Variables.Set("chatId", session.Id);
        context.Variables.Set("userId", "DefaultUser");
        context.Variables.Set("userName", "Default User");
        context.Variables.Set("messageType", "0");

        await plugin.ChatAsync("What is the exact distance from Earth to Neptune?", "DefaultUser", "Default User", session.Id, "0", context);

        // 1. LLM must NOT have been invoked.
        Assert.Equal(0, spyChat.CallCount);

        // 2. Refusal message must have reached the client via SignalR ReceiveMessage.
        var receivedBot = capturingHub.ClientProxy.SentMessages
            .Where(m => m.Method == "ReceiveMessage" && m.Args.Length >= 3)
            .Select(m => m.Args[2] as CopilotChatMessage)
            .LastOrDefault(m => m is not null && m.AuthorRole == CopilotChatMessage.AuthorRoles.Bot);

        Assert.NotNull(receivedBot);
        Assert.Equal(EvidenceGate.DefaultInsufficientEvidenceMessage, receivedBot!.Content);
        Assert.DoesNotContain("**Sources:**", receivedBot.Content, StringComparison.Ordinal);
        Assert.True(receivedBot.Citations is null || !receivedBot.Citations.Any());

        // 3. Refusal message must be persisted in ChatMessageRepository without footer or citations.
        var persisted = (await messageRepo.FindByChatIdAsync(session.Id))
            .Where(m => m.AuthorRole == CopilotChatMessage.AuthorRoles.Bot)
            .ToList();

        Assert.Single(persisted);
        Assert.Equal(EvidenceGate.DefaultInsufficientEvidenceMessage, persisted[0].Content);
        Assert.DoesNotContain("**Sources:**", persisted[0].Content, StringComparison.Ordinal);
        Assert.True(persisted[0].Citations is null || !persisted[0].Citations!.Any());
    }

    private sealed class SpyChatCompletion : IChatCompletion
    {
        public int CallCount { get; private set; }

        public IReadOnlyDictionary<string, string> Attributes { get; } = new Dictionary<string, string>();

        public ChatHistory CreateNewChat(string? instructions = null)
        {
            var h = new ChatHistory();
            if (!string.IsNullOrWhiteSpace(instructions))
            {
                h.AddSystemMessage(instructions);
            }
            return h;
        }

        public Task<IReadOnlyList<IChatResult>> GetChatCompletionsAsync(ChatHistory chat, AIRequestSettings? requestSettings = null, CancellationToken cancellationToken = default)
        {
            this.CallCount++;
            throw new InvalidOperationException("LLM should NOT be invoked when EvidenceGate blocks.");
        }

        public async IAsyncEnumerable<IChatStreamingResult> GetStreamingChatCompletionsAsync(ChatHistory chat, AIRequestSettings? requestSettings = null, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            this.CallCount++;
            await Task.CompletedTask;
            throw new InvalidOperationException("LLM streaming should NOT be invoked when EvidenceGate blocks.");
#pragma warning disable CS0162
            yield break;
#pragma warning restore CS0162
        }
    }

    private sealed class EmptySearchKernelMemory : IKernelMemory
    {
        public Task<SearchResult> SearchAsync(string query, string? index = null, MemoryFilter? filter = null, ICollection<MemoryFilter>? filters = null, double minRelevance = 0, int limit = -1, CancellationToken cancellationToken = default)
            => Task.FromResult(new SearchResult { Query = query });

        public Task<string> ImportDocumentAsync(Document document, string? index = null, IEnumerable<string>? steps = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<string> ImportDocumentAsync(string filePath, string? documentId = null, TagCollection? tags = null, string? index = null, IEnumerable<string>? steps = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<string> ImportDocumentAsync(DocumentUploadRequest uploadRequest, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<string> ImportDocumentAsync(Stream content, string? fileName = null, string? documentId = null, TagCollection? tags = null, string? index = null, IEnumerable<string>? steps = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<string> ImportTextAsync(string text, string? documentId = null, TagCollection? tags = null, string? index = null, IEnumerable<string>? steps = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<string> ImportWebPageAsync(string url, string? documentId = null, TagCollection? tags = null, string? index = null, IEnumerable<string>? steps = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<IEnumerable<IndexDetails>> ListIndexesAsync(CancellationToken cancellationToken = default) => Task.FromResult<IEnumerable<IndexDetails>>(Array.Empty<IndexDetails>());
        public Task DeleteIndexAsync(string? index = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task DeleteDocumentAsync(string documentId, string? index = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<bool> IsDocumentReadyAsync(string documentId, string? index = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<DataPipelineStatus?> GetDocumentStatusAsync(string documentId, string? index = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<MemoryAnswer> AskAsync(string question, string? index = null, MemoryFilter? filter = null, ICollection<MemoryFilter>? filters = null, double minRelevance = 0, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    private sealed class CapturingHubContext : IHubContext<MessageRelayHub>
    {
        public CapturingClientProxy ClientProxy { get; } = new();
        public IHubClients Clients => new CapturingHubClients(this.ClientProxy);
        public IGroupManager Groups => throw new NotSupportedException();
    }

    private sealed class CapturingHubClients : IHubClients
    {
        private readonly IClientProxy _proxy;
        public CapturingHubClients(IClientProxy proxy) { this._proxy = proxy; }
        public IClientProxy All => this._proxy;
        public IClientProxy AllExcept(IReadOnlyList<string> excludedConnectionIds) => this._proxy;
        public IClientProxy Client(string connectionId) => this._proxy;
        public IClientProxy Clients(IReadOnlyList<string> connectionIds) => this._proxy;
        public IClientProxy Group(string groupName) => this._proxy;
        public IClientProxy GroupExcept(string groupName, IReadOnlyList<string> excludedConnectionIds) => this._proxy;
        public IClientProxy Groups(IReadOnlyList<string> groupNames) => this._proxy;
        public IClientProxy User(string userId) => this._proxy;
        public IClientProxy Users(IReadOnlyList<string> userIds) => this._proxy;
    }

    private sealed class CapturingClientProxy : IClientProxy
    {
        public List<(string Method, object?[] Args)> SentMessages { get; } = new();

        public Task SendCoreAsync(string method, object?[] args, CancellationToken cancellationToken = default)
        {
            this.SentMessages.Add((method, args));
            return Task.CompletedTask;
        }
    }

    private sealed class PassthroughSanitizationService : IMetapromptSanitizationService
    {
        public CopilotChat.WebApi.Models.Response.BotResponsePrompt BotResponsePrompt(CopilotChat.WebApi.Models.Response.BotResponsePrompt botResponsePrompt) => botResponsePrompt;
        public ChatSession ChatSession(ChatSession chatSession) => chatSession;
        public CopilotChatMessage CopilotChatMessage(CopilotChatMessage chatMessage) => chatMessage;
    }

    private sealed class NoOpPrometheusTelemetryService : IPrometheusTelemetryService
    {
        public void RecordMetric(string metricName, double value) { }
    }

    private sealed class NoOpRagService : IRagService
    {
        public bool IsRagEnabled() => false;
        public string GetDocument(string? userInput, string? chatId) => string.Empty;
    }
}
