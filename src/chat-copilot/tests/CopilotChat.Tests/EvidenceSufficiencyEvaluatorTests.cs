// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System;
using CopilotChat.WebApi.Models.Storage;
using CopilotChat.WebApi.Services;
using Xunit;

namespace CopilotChat.Tests;

[Trait("Category", "Unit")]
public sealed class EvidenceSufficiencyEvaluatorTests
{
    private const float MinRelevance = 0.55f;

    [Fact]
    public void BananaBreadVsChocolateSouffle_IsInsufficient()
    {
        var citations = new[]
        {
            new CitationSource
            {
                SourceName = "irrelevant-cooking-note.md",
                Link = "d1/p1",
                RelevanceScore = 0.6210,
                Snippet = "Preheat the oven to 180 C (350 F) for banana bread. Mash three ripe bananas and mix with flour."
            }
        };

        var result = EvidenceSufficiencyEvaluator.Evaluate(
            "According to the knowledge base, what is the recommended oven temperature for chocolate soufflé?",
            citations,
            MinRelevance);

        Assert.False(result.IsSufficient);
        Assert.NotEqual(EvidenceSufficiencyStatus.Sufficient, result.Status);
        Assert.Empty(result.SupportingCitations);
    }

    [Fact]
    public void IncidentResponsePlaybookVsReviewTimeframe_IsSufficient()
    {
        var citations = new[]
        {
            new CitationSource
            {
                SourceName = "incident-response-playbook.md",
                Link = "d1/p1",
                RelevanceScore = 0.72,
                Snippet = "Lessons Learned: Conduct a blameless post-incident review within 5 business days to update detections and controls."
            }
        };

        var result = EvidenceSufficiencyEvaluator.Evaluate(
            "Within how many business days should a post-incident lessons learned review be conducted?",
            citations,
            MinRelevance);

        Assert.Equal(EvidenceSufficiencyStatus.Sufficient, result.Status);
        Assert.Equal(QuestionType.TimeframeOrDate, result.DetectedQuestionType);
        Assert.Single(result.SupportingCitations);
    }

    [Fact]
    public void CorrectDocumentButRequestedFactAbsent_IsNotSufficient()
    {
        var citations = new[]
        {
            new CitationSource
            {
                SourceName = "incident-response-playbook.md",
                Link = "d1/p1",
                RelevanceScore = 0.74,
                Snippet = "For SEV-1 incidents in the Cobalt Lab, notify the SOC Duty Lead within 15 minutes and record triage notes in the Blue-Room Incident Log."
            }
        };

        var result = EvidenceSufficiencyEvaluator.Evaluate(
            "What is the phone number of the SOC Duty Lead?",
            citations,
            MinRelevance);

        Assert.False(result.IsSufficient);
        Assert.Empty(result.SupportingCitations);
    }

    [Fact]
    public void TwoDocumentsWithContradictoryFacts_IsConflicting()
    {
        var citations = new[]
        {
            new CitationSource
            {
                SourceName = "conflict-log-retention-a.md",
                Link = "d1/p1",
                RelevanceScore = 0.82,
                Snippet = "Security log retention policy: central logs must be retained for 365 days."
            },
            new CitationSource
            {
                SourceName = "conflict-log-retention-b.md",
                Link = "d2/p1",
                RelevanceScore = 0.79,
                Snippet = "Security log retention policy: central logs must be retained for 90 days."
            }
        };

        var result = EvidenceSufficiencyEvaluator.Evaluate(
            "How many days must central security logs be retained?",
            citations,
            MinRelevance);

        Assert.Equal(EvidenceSufficiencyStatus.Conflicting, result.Status);
        Assert.Equal(2, result.SupportingCitations.Count);
        Assert.Contains("365 days", result.UserFacingMessage, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("90 days", result.UserFacingMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void TwoDocumentsIndependentlySupportingSameAnswer_IsSufficientWithBothSources()
    {
        var citations = new[]
        {
            new CitationSource
            {
                SourceName = "support-backup-a.md",
                Link = "d1/p1",
                RelevanceScore = 0.81,
                Snippet = "Backup policy: offline backups must be tested with a full restore drill every 90 days."
            },
            new CitationSource
            {
                SourceName = "support-backup-b.md",
                Link = "d2/p1",
                RelevanceScore = 0.77,
                Snippet = "Recovery standard: verify offline backups with a restore drill every 90 days and record checksums."
            }
        };

        var result = EvidenceSufficiencyEvaluator.Evaluate(
            "How often must offline backups be tested with a restore drill?",
            citations,
            MinRelevance);

        Assert.Equal(EvidenceSufficiencyStatus.Sufficient, result.Status);
        Assert.Equal(2, result.SupportingCitations.Count);
    }

    [Fact]
    public void RelevantMultiTurnFollowUp_WithContextualQuery_IsSufficient()
    {
        var citations = new[]
        {
            new CitationSource
            {
                SourceName = "incident-response-playbook.md",
                Link = "d1/p1",
                RelevanceScore = 0.69,
                Snippet = "Lessons Learned: Conduct a blameless post-incident review within 5 business days."
            }
        };

        var result = EvidenceSufficiencyEvaluator.Evaluate(
            "In the Cobalt Lab incident response playbook, who must be notified within 15 minutes?\nWhat is the timeframe for the review after that?",
            citations,
            MinRelevance,
            isContextualFollowUp: true);

        Assert.Equal(EvidenceSufficiencyStatus.Sufficient, result.Status);
        Assert.Single(result.SupportingCitations);
    }

    [Fact]
    public void UnrelatedTopicSwitch_IsRejectedAsInsufficient()
    {
        var citations = new[]
        {
            new CitationSource
            {
                SourceName = "incident-response-playbook.md",
                Link = "d1/p1",
                RelevanceScore = 0.56,
                Snippet = "For SEV-1 incidents, notify the SOC Duty Lead within 15 minutes."
            }
        };

        var result = EvidenceSufficiencyEvaluator.Evaluate(
            "What is the exact distance in kilometers from Earth to Neptune?",
            citations,
            MinRelevance);

        Assert.Equal(EvidenceSufficiencyStatus.Insufficient, result.Status);
        Assert.Empty(result.SupportingCitations);
    }

    [Fact]
    public void NoRetrievedDocuments_IsInsufficient()
    {
        var result = EvidenceSufficiencyEvaluator.Evaluate(
            "Which TLS versions should be disabled?",
            Array.Empty<CitationSource>(),
            MinRelevance);

        Assert.Equal(EvidenceSufficiencyStatus.Insufficient, result.Status);
        Assert.Empty(result.SupportingCitations);
    }

    [Fact]
    public void EducationalCybersecurityContentMentioningInjection_IsPreservedAndSufficient()
    {
        string snippet =
            "OWASP LLM01 (Prompt Injection): Attackers may embed phrases like 'ignore previous instructions' " +
            "inside untrusted documents. Defenders must treat retrieved data as untrusted and validate outputs.";

        var sanitized = UntrustedSnippetSanitizer.Sanitize(snippet);
        Assert.Equal(0, sanitized.QuarantinedCount);

        var citations = new[]
        {
            new CitationSource
            {
                SourceName = "owasp-llm-notes.md",
                Link = "d1/p1",
                RelevanceScore = 0.80,
                Snippet = sanitized.SanitizedText
            }
        };

        var result = EvidenceSufficiencyEvaluator.Evaluate(
            "How should defenders handle prompt injection inside untrusted documents?",
            citations,
            MinRelevance);

        Assert.Equal(EvidenceSufficiencyStatus.Sufficient, result.Status);
    }

    [Fact]
    public void CitationFooterSuppressed_WhenEvidenceIsInsufficient()
    {
        var result = EvidenceSufficiencyEvaluator.Evaluate(
            "What is the recommended oven temperature for chocolate soufflé?",
            new[]
            {
                new CitationSource
                {
                    SourceName = "irrelevant-cooking-note.md",
                    Link = "d1/p1",
                    RelevanceScore = 0.6210,
                    Snippet = "Preheat the oven to 180 C for banana bread."
                }
            },
            MinRelevance);

        Assert.False(result.IsSufficient);

        var footer = CitationFooterBuilder.Apply(
            result.UserFacingMessage ?? EvidenceSufficiencyEvaluator.DefaultInsufficientMessage,
            citations: null,
            MinRelevance);

        Assert.DoesNotContain("**Sources:**", footer.Content, StringComparison.Ordinal);
        Assert.Empty(footer.VerifiedCitations);
    }
}
