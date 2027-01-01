// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System;
using System.Collections.Generic;
using System.Linq;
using CopilotChat.WebApi.Models.Storage;

namespace CopilotChat.WebApi.Services;

/// <summary>
/// Deterministic evidence gate for explicit strict knowledge-base mode.
/// When enabled (and Kernel Memory is active), blocks LLM invocation whenever
/// retrieval returns no qualifying citations above the configured relevance threshold,
/// preventing answers from pretrained memory and eliminating misleading citations.
/// </summary>
/// <remarks>
/// This gate intentionally does NOT rely on a heuristic greeting/intent allowlist.
/// Multi-turn follow-up questions that do not repeat document keywords may be blocked
/// when prior-turn verified evidence is not re-injected into retrieval.
/// </remarks>
public static class EvidenceGate
{
    /// <summary>
    /// Default honest refusal message returned when strict knowledge-base mode has no qualifying evidence.
    /// </summary>
    public const string DefaultInsufficientEvidenceMessage =
        "The knowledge base does not contain sufficient supporting evidence to answer this question. " +
        "Please verify your query or upload a relevant document.";

    /// <summary>
    /// Evaluates whether the current request should be short-circuited before calling the LLM.
    /// </summary>
    /// <param name="citations">Retrieved citations from the current turn.</param>
    /// <param name="minRelevance">Minimum cosine relevance required for qualifying evidence.</param>
    /// <param name="isStrictModeEnabled">Whether strict knowledge-base evidence gating is explicitly enabled.</param>
    /// <param name="isMemoryDisabled">Whether Kernel Memory is disabled (e.g., local Ollama chat-only fallback).</param>
    /// <param name="refusalMessage">Optional custom refusal message.</param>
    /// <param name="usedContextualReRetrieval">True when the qualifying citations came from contextual re-retrieval.</param>
    /// <returns>A deterministic <see cref="EvidenceGateDecision"/>.</returns>
    public static EvidenceGateDecision Evaluate(
        IEnumerable<CitationSource>? citations,
        float minRelevance,
        bool isStrictModeEnabled,
        bool isMemoryDisabled,
        string? refusalMessage = null,
        bool usedContextualReRetrieval = false)
    {
        if (!isStrictModeEnabled)
        {
            return EvidenceGateDecision.Allow("Strict evidence gate is disabled.", EvidenceSourceType.GateDisabled);
        }

        if (isMemoryDisabled)
        {
            return EvidenceGateDecision.Allow("Kernel Memory is disabled (chat-only fallback mode).", EvidenceSourceType.MemoryDisabled);
        }

        bool hasQualifyingEvidence = citations is not null &&
            citations.Any(c =>
                c is not null &&
                (!string.IsNullOrWhiteSpace(c.SourceName) || !string.IsNullOrWhiteSpace(c.Link)) &&
                c.RelevanceScore >= minRelevance);

        if (hasQualifyingEvidence)
        {
            EvidenceSourceType sourceType = usedContextualReRetrieval
                ? EvidenceSourceType.ContextualReRetrieval
                : EvidenceSourceType.DirectRetrieval;
            return EvidenceGateDecision.Allow("At least one qualifying citation meets the relevance threshold.", sourceType);
        }

        string message = string.IsNullOrWhiteSpace(refusalMessage)
            ? DefaultInsufficientEvidenceMessage
            : refusalMessage.Trim();

        return EvidenceGateDecision.Block(
            message,
            "Strict knowledge-base mode: no qualifying retrieved evidence met the relevance threshold.");
    }
}

/// <summary>
/// Distinguishes the origin of evidence allowed through <see cref="EvidenceGate"/>.
/// </summary>
public enum EvidenceSourceType
{
    None,
    DirectRetrieval,
    ContextualReRetrieval,
    GateDisabled,
    MemoryDisabled
}

/// <summary>
/// Result of evaluating <see cref="EvidenceGate"/>.
/// </summary>
public sealed class EvidenceGateDecision
{
    private EvidenceGateDecision(bool shouldShortCircuit, string refusalMessage, string reason, EvidenceSourceType evidenceSource)
    {
        this.ShouldShortCircuit = shouldShortCircuit;
        this.RefusalMessage = refusalMessage;
        this.Reason = reason;
        this.EvidenceSource = evidenceSource;
    }

    /// <summary>
    /// True when the request must be answered with <see cref="RefusalMessage"/> without calling the LLM.
    /// </summary>
    public bool ShouldShortCircuit { get; }

    /// <summary>
    /// Honest refusal message returned when <see cref="ShouldShortCircuit"/> is true.
    /// </summary>
    public string RefusalMessage { get; }

    /// <summary>
    /// Diagnostic explanation of the gate decision.
    /// </summary>
    public string Reason { get; }

    /// <summary>
    /// Origin of evidence supporting this decision.
    /// </summary>
    public EvidenceSourceType EvidenceSource { get; }

    public static EvidenceGateDecision Allow(string reason, EvidenceSourceType evidenceSource = EvidenceSourceType.DirectRetrieval)
        => new(false, string.Empty, reason, evidenceSource);

    public static EvidenceGateDecision Block(string refusalMessage, string reason)
        => new(true, refusalMessage, reason, EvidenceSourceType.None);
}
