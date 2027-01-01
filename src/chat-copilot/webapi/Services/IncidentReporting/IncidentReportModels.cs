// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System;
using System.Collections.Generic;
using CopilotChat.WebApi.Services.LogAnalysis;

namespace CopilotChat.WebApi.Services.IncidentReporting;

/// <summary>
/// Request payload for <c>POST /incidents/report</c>.
/// Consumes an existing <see cref="LogAnalysisReport"/> produced by <see cref="SecurityLogAnalystService"/>.
/// </summary>
public sealed class IncidentReportRequest
{
    public LogAnalysisReport? AnalysisReport { get; set; }

    public string? IncidentTitle { get; set; }

    public string? AnalysisScope { get; set; }
}

/// <summary>
/// A finding copied directly from the validated backend analysis with traceable record references.
/// </summary>
public sealed class IncidentFinding
{
    public string FindingId { get; set; } = string.Empty;

    public string RuleId { get; set; } = string.Empty;

    public LogFindingSeverity Severity { get; set; } = LogFindingSeverity.Info;

    public string Title { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    public string Reason { get; set; } = string.Empty;

    public string ConfidenceAndLimitations { get; set; } = string.Empty;

    public List<string> SupportingRecordIds { get; set; } = new();

    public List<string> MissingRecordReferences { get; set; } = new();

    public List<string> RecommendedInvestigationSteps { get; set; } = new();

    public List<string> KnowledgeBaseReferences { get; set; } = new();
}

/// <summary>
/// A chronological timeline entry preserving original record fields without fabricating missing data.
/// </summary>
public sealed class IncidentTimelineEntry
{
    public string RecordId { get; set; } = string.Empty;

    public int LineNumber { get; set; }

    public DateTimeOffset? Timestamp { get; set; }

    public LogPlatform Platform { get; set; } = LogPlatform.Unknown;

    public string? EventId { get; set; }

    public LogEventType EventType { get; set; } = LogEventType.Unknown;

    public string Description { get; set; } = string.Empty;

    public LogParsingStatus ParsingStatus { get; set; } = LogParsingStatus.Malformed;

    public bool IsDuplicate { get; set; }

    public bool ContainedQuarantinedDirective { get; set; }

    public bool HasContradictoryDescription { get; set; }
}

/// <summary>
/// A factual statement directly supported by parsed records or deterministic findings.
/// </summary>
public sealed class ConfirmedFact
{
    public string FactId { get; set; } = string.Empty;

    public string Statement { get; set; } = string.Empty;

    public List<string> SupportingRecordIds { get; set; } = new();

    public List<string> SupportingFindingIds { get; set; } = new();
}

/// <summary>
/// An unconfirmed interpretation requiring additional evidence before drawing conclusions.
/// </summary>
public sealed class IncidentHypothesis
{
    public string HypothesisId { get; set; } = string.Empty;

    public string Statement { get; set; } = string.Empty;

    public bool IsUnconfirmed { get; set; } = true;

    public List<string> MotivatingRecordIds { get; set; } = new();

    public List<string> MotivatingFindingIds { get; set; } = new();

    public List<string> RequiredAdditionalEvidence { get; set; } = new();
}

/// <summary>
/// Evidence-grounded, read-only Incident Response Report derived deterministically from a <see cref="LogAnalysisReport"/>.
/// </summary>
public sealed class IncidentReport
{
    public string ReportId { get; set; } = string.Empty;

    public DateTimeOffset CreatedAtUtc { get; set; }

    public string IncidentTitle { get; set; } = string.Empty;

    public string ExecutiveSummary { get; set; } = string.Empty;

    public string OverallAssessment { get; set; } = string.Empty;

    public string AnalysisScope { get; set; } = string.Empty;

    public int TotalAnalyzedRecords { get; set; }

    public int FindingCount { get; set; }

    public LogFindingSeverity? HighestObservedSeverity { get; set; }

    public List<IncidentFinding> Findings { get; set; } = new();

    public List<IncidentTimelineEntry> Timeline { get; set; } = new();

    public List<ConfirmedFact> ConfirmedFacts { get; set; } = new();

    public List<IncidentHypothesis> Hypotheses { get; set; } = new();

    public List<string> RecommendedInvestigationSteps { get; set; } = new();

    public List<string> RelevantKnowledgeBaseReferences { get; set; } = new();

    public List<string> UnresolvedQuestions { get; set; } = new();

    public List<string> EvidenceGaps { get; set; } = new();

    public List<string> Limitations { get; set; } = new();

    public List<string> EvidenceIntegrityWarnings { get; set; } = new();

    public string Conclusion { get; set; } = string.Empty;

    public bool IsReadOnly { get; set; } = true;

    public string MarkdownReport { get; set; } = string.Empty;
}

/// <summary>
/// Result wrapper returned by <see cref="IncidentReportBuilder.Build"/>.
/// </summary>
public sealed record IncidentReportBuildResult(
    bool IsValid,
    IReadOnlyList<string> ValidationErrors,
    IncidentReport? Report);
