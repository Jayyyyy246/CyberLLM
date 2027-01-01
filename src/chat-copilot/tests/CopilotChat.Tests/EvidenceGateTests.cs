// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System;
using CopilotChat.WebApi.Models.Storage;
using CopilotChat.WebApi.Services;
using Xunit;

namespace CopilotChat.Tests;

[Trait("Category", "Unit")]
public sealed class EvidenceGateTests
{
    [Fact]
    public void ZeroRetrievedDocuments_StrictMode_BlocksLlmInvocation()
    {
        var nullDecision = EvidenceGate.Evaluate(null, minRelevance: 0.55f, isStrictModeEnabled: true, isMemoryDisabled: false);
        var emptyDecision = EvidenceGate.Evaluate(Array.Empty<CitationSource>(), minRelevance: 0.55f, isStrictModeEnabled: true, isMemoryDisabled: false);

        Assert.True(nullDecision.ShouldShortCircuit);
        Assert.Equal(EvidenceGate.DefaultInsufficientEvidenceMessage, nullDecision.RefusalMessage);
        Assert.True(emptyDecision.ShouldShortCircuit);
        Assert.Equal(EvidenceGate.DefaultInsufficientEvidenceMessage, emptyDecision.RefusalMessage);
    }

    [Fact]
    public void DocumentsBelowThreshold_StrictMode_BlocksLlmInvocation()
    {
        var citations = new[]
        {
            new CitationSource { SourceName = "irrelevant-cooking-note.md", Link = "d1/p1", RelevanceScore = 0.40 },
            new CitationSource { SourceName = "networking-basics.md", Link = "d2/p1", RelevanceScore = 0.54 }
        };

        var decision = EvidenceGate.Evaluate(citations, minRelevance: 0.55f, isStrictModeEnabled: true, isMemoryDisabled: false);

        Assert.True(decision.ShouldShortCircuit);
        Assert.False(string.IsNullOrWhiteSpace(decision.RefusalMessage));
    }

    [Fact]
    public void OneValidDocument_StrictMode_AllowsLlmInvocation()
    {
        var citations = new[]
        {
            new CitationSource { SourceName = "forensics-fundamentals.md", Link = "d1/p1", RelevanceScore = 0.72 }
        };

        var decision = EvidenceGate.Evaluate(citations, minRelevance: 0.55f, isStrictModeEnabled: true, isMemoryDisabled: false);

        Assert.False(decision.ShouldShortCircuit);
    }

    [Fact]
    public void ValidAndIrrelevantDocumentsTogether_AllowsLlmAndFooterExcludesIrrelevant()
    {
        var citations = new[]
        {
            new CitationSource { SourceName = "forensics-fundamentals.md", Link = "d1/p1", RelevanceScore = 0.81 },
            new CitationSource { SourceName = "irrelevant-cooking-note.md", Link = "d2/p1", RelevanceScore = 0.38 }
        };

        var decision = EvidenceGate.Evaluate(citations, minRelevance: 0.55f, isStrictModeEnabled: true, isMemoryDisabled: false);
        Assert.False(decision.ShouldShortCircuit);

        var attribution = CitationFooterBuilder.Apply("Use SHA-256 hashing.", citations, minRelevance: 0.55f);
        Assert.Single(attribution.VerifiedCitations);
        Assert.Equal("forensics-fundamentals.md", attribution.VerifiedCitations[0].SourceName);
        Assert.DoesNotContain("irrelevant-cooking-note.md", attribution.Content, StringComparison.Ordinal);
    }

    [Fact]
    public void DisabledGate_AllowsLlmInvocationEvenWithNoEvidence()
    {
        var decision = EvidenceGate.Evaluate(null, minRelevance: 0.55f, isStrictModeEnabled: false, isMemoryDisabled: false);

        Assert.False(decision.ShouldShortCircuit);
    }

    [Fact]
    public void ChatOnlyFallback_MemoryDisabled_AllowsLlmInvocation()
    {
        var decision = EvidenceGate.Evaluate(null, minRelevance: 0.55f, isStrictModeEnabled: true, isMemoryDisabled: true);

        Assert.False(decision.ShouldShortCircuit);
    }
}
