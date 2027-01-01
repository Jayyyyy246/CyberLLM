// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace CopilotChat.WebApi.Services.LogAnalysis;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum LogPlatform
{
    Unknown,
    Windows,
    Linux,
    Json
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum LogParsingStatus
{
    Parsed,
    PartialMissingTimestamp,
    Malformed
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum LogEventType
{
    Unknown,
    AuthenticationFailure,
    AuthenticationSuccess,
    AccountLockout,
    PrivilegeEvent,
    AuditOrSystem
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum LogFindingSeverity
{
    Info,
    Low,
    Medium,
    High
}

/// <summary>
/// Normalized representation of a single user-provided log record.
/// Missing fields remain null/empty; values are never invented.
/// </summary>
public sealed class NormalizedLogEvent
{
    public string RecordId { get; set; } = string.Empty;

    public int LineNumber { get; set; }

    public DateTimeOffset? Timestamp { get; set; }

    public LogPlatform Platform { get; set; } = LogPlatform.Unknown;

    public string? EventId { get; set; }

    public LogEventType EventType { get; set; } = LogEventType.Unknown;

    public string? Source { get; set; }

    public string? Account { get; set; }

    public string? SourceAddress { get; set; }

    public string Description { get; set; } = string.Empty;

    public string OriginalRecord { get; set; } = string.Empty;

    public LogParsingStatus ParsingStatus { get; set; } = LogParsingStatus.Malformed;

    public bool IsDuplicate { get; set; }

    public string? DuplicateOfRecordId { get; set; }

    public bool ContainedQuarantinedDirective { get; set; }

    public bool HasContradictoryDescription { get; set; }
}

/// <summary>
/// Deterministic defensive finding produced by <see cref="SecurityLogDetector"/>.
/// </summary>
public sealed class LogFinding
{
    public string FindingId { get; set; } = string.Empty;

    public string RuleId { get; set; } = string.Empty;

    public LogFindingSeverity Severity { get; set; } = LogFindingSeverity.Info;

    public string Title { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    public List<string> SupportingRecordIds { get; set; } = new();

    public string Reason { get; set; } = string.Empty;

    public string ConfidenceAndLimitations { get; set; } = string.Empty;

    public List<string> RecommendedInvestigationSteps { get; set; } = new();

    public List<string> KnowledgeBaseReferences { get; set; } = new();
}

/// <summary>
/// Summary of user-provided log input.
/// </summary>
public sealed class LogInputSummary
{
    public int InputByteLength { get; set; }

    public int TotalRecords { get; set; }

    public int ParsedRecords { get; set; }

    public int MissingTimestampRecords { get; set; }

    public int MalformedRecords { get; set; }

    public int DuplicateRecords { get; set; }

    public int QuarantinedDirectiveRecords { get; set; }
}

/// <summary>
/// Structured read-only investigation report returned by <see cref="SecurityLogAnalystService"/>.
/// Evidence provenance is kept strictly separate from any optional LLM narrative explanation.
/// </summary>
public sealed class LogAnalysisReport
{
    public string ExecutiveSummary { get; set; } = string.Empty;

    public LogInputSummary InputSummary { get; set; } = new();

    public List<NormalizedLogEvent> Timeline { get; set; } = new();

    public List<LogFinding> Findings { get; set; } = new();

    public Dictionary<string, string> SeverityExplanations { get; set; } = new();

    public List<string> RecommendedInvestigationSteps { get; set; } = new();

    public List<string> UncertaintiesAndLimitations { get; set; } = new();

    public List<string> RelevantKnowledgeBaseReferences { get; set; } = new();

    public bool IsReadOnly { get; } = true;
}

/// <summary>
/// Result of validating and parsing raw log input.
/// </summary>
public sealed class LogParseResult
{
    public int InputByteLength { get; set; }

    public List<NormalizedLogEvent> Events { get; set; } = new();

    public List<string> ValidationErrors { get; set; } = new();

    public bool IsValid => this.ValidationErrors.Count == 0;
}
