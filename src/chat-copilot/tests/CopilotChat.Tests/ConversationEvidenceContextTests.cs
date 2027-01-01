// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System;
using System.Threading.Tasks;
using CopilotChat.WebApi.Models.Storage;
using CopilotChat.WebApi.Services;
using Xunit;

namespace CopilotChat.Tests;

[Trait("Category", "Unit")]
public sealed class ConversationEvidenceContextTests
{
    private static CitationSource SampleCitation(string name = "incident-response-playbook.md") => new()
    {
        SourceName = name,
        Link = "doc-1/part-1",
        RelevanceScore = 0.78
    };

    [Fact]
    public void IsolatesEvidenceByUserIdAndChatId()
    {
        var ctx = new ConversationEvidenceContext();
        ctx.RecordGroundedTurn("userA", "chat1", "Cobalt Lab SEV-1", new[] { SampleCitation() });

        Assert.NotNull(ctx.TryGetGrounded("userA", "chat1"));
        Assert.Null(ctx.TryGetGrounded("userB", "chat1")); // different user, same chatId
        Assert.Null(ctx.TryGetGrounded("userA", "chat2")); // same user, different chatId
    }

    [Fact]
    public void Clear_RemovesGroundedStateAfterUnsupportedTurn()
    {
        var ctx = new ConversationEvidenceContext();
        ctx.RecordGroundedTurn("userA", "chat1", "Cobalt Lab SEV-1", new[] { SampleCitation() });
        ctx.Clear("userA", "chat1");

        Assert.Null(ctx.TryGetGrounded("userA", "chat1"));
    }

    [Fact]
    public void ExpiresEntriesAfterTtl()
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        var ctx = new ConversationEvidenceContext(maxEntries: 10, ttl: TimeSpan.FromMinutes(5), utcNow: () => now);
        ctx.RecordGroundedTurn("userA", "chat1", "Cobalt Lab SEV-1", new[] { SampleCitation() });

        now = now.AddMinutes(6);
        Assert.Null(ctx.TryGetGrounded("userA", "chat1"));
    }

    [Fact]
    public void EnforcesBoundedCapacity()
    {
        var ctx = new ConversationEvidenceContext(maxEntries: 3, ttl: TimeSpan.FromMinutes(30));
        for (int i = 0; i < 10; i++)
        {
            ctx.RecordGroundedTurn("userA", $"chat-{i}", $"query-{i}", new[] { SampleCitation() });
        }

        Assert.True(ctx.Count <= 3);
        Assert.NotNull(ctx.TryGetGrounded("userA", "chat-9"));
    }

    [Fact]
    public async Task HandlesConcurrentConversationAccessSafely()
    {
        var ctx = new ConversationEvidenceContext(maxEntries: 64, ttl: TimeSpan.FromMinutes(10));
        var tasks = new Task[32];

        for (int i = 0; i < tasks.Length; i++)
        {
            int idx = i;
            tasks[i] = Task.Run(() =>
            {
                string userId = $"user-{idx % 4}";
                string chatId = $"chat-{idx}";
                ctx.RecordGroundedTurn(userId, chatId, $"question-{idx}", new[] { SampleCitation($"doc-{idx}.md") });
                var retrieved = ctx.TryGetGrounded(userId, chatId);
                Assert.NotNull(retrieved);
                Assert.Equal($"doc-{idx}.md", retrieved!.LastVerifiedSources[0].SourceName);
            });
        }

        await Task.WhenAll(tasks);
        Assert.True(ctx.Count <= 64);
    }

    [Fact]
    public void IsEligibleFollowUp_AllowsReferential_RejectsStandaloneTopicSwitch()
    {
        Assert.True(ConversationEvidenceContext.IsEligibleFollowUp("What is the timeframe for the review after that?"));
        Assert.True(ConversationEvidenceContext.IsEligibleFollowUp("Tell me more about it."));
        Assert.False(ConversationEvidenceContext.IsEligibleFollowUp("According to the knowledge base, what is the exact distance from Earth to Neptune?"));
    }
}
