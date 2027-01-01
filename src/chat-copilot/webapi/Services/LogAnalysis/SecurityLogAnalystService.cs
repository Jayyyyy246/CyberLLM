// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System;
using System.Collections.Generic;
using System.Linq;

namespace CopilotChat.WebApi.Services.LogAnalysis;

/// <summary>
/// Read-only defensive Security Log Analyst orchestrator.
/// Produces deterministic structured investigation reports strictly from parsed input records.
/// </summary>
public sealed class SecurityLogAnalystService
{
    public LogAnalysisResult Analyze(string? rawLogInput, int maxInputBytes = SecurityLogParser.DefaultMaxInputBytes)
    {
        LogParseResult parseResult = SecurityLogParser.Parse(rawLogInput, maxInputBytes);
        if (!parseResult.IsValid)
        {
            return new LogAnalysisResult(false, parseResult.ValidationErrors, null);
        }

        IReadOnlyList<LogFinding> findings = SecurityLogDetector.Detect(parseResult.Events);

        var summary = new LogInputSummary
        {
            InputByteLength = parseResult.InputByteLength,
            TotalRecords = parseResult.Events.Count,
            ParsedRecords = parseResult.Events.Count(e => e.ParsingStatus == LogParsingStatus.Parsed),
            MissingTimestampRecords = parseResult.Events.Count(e => e.ParsingStatus == LogParsingStatus.PartialMissingTimestamp),
            MalformedRecords = parseResult.Events.Count(e => e.ParsingStatus == LogParsingStatus.Malformed),
            DuplicateRecords = parseResult.Events.Count(e => e.IsDuplicate),
            QuarantinedDirectiveRecords = parseResult.Events.Count(e => e.ContainedQuarantinedDirective)
        };

        int highCount = findings.Count(f => f.Severity == LogFindingSeverity.High);
        int mediumCount = findings.Count(f => f.Severity == LogFindingSeverity.Medium);
        int lowOrInfoCount = findings.Count(f => f.Severity is LogFindingSeverity.Low or LogFindingSeverity.Info);

        string execSummary =
            $"Read-only analysis of {summary.TotalRecords} record(s) " +
            $"({summary.ParsedRecords} parsed, {summary.MissingTimestampRecords} missing timestamp, " +
            $"{summary.MalformedRecords} malformed, {summary.DuplicateRecords} duplicate, " +
            $"{summary.QuarantinedDirectiveRecords} quarantined directive(s)). " +
            $"Identified {findings.Count} finding(s): {highCount} High, {mediumCount} Medium, {lowOrInfoCount} Low/Info. " +
            $"Findings indicate patterns requiring human review — NOT proof of compromise.";

        var allSteps = findings
            .SelectMany(f => f.RecommendedInvestigationSteps)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var allKbRefs = findings
            .SelectMany(f => f.KnowledgeBaseReferences)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(r => r, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var report = new LogAnalysisReport
        {
            ExecutiveSummary = execSummary,
            InputSummary = summary,
            Timeline = parseResult.Events,
            Findings = findings.ToList(),
            SeverityExplanations = new Dictionary<string, string>
            {
                [nameof(LogFindingSeverity.High)] = "High investigation priority pattern (e.g., successful authentication after repeated failures). Does NOT prove compromise.",
                [nameof(LogFindingSeverity.Medium)] = "Notable pattern warranting verification against authorized activity, credential changes, or change tickets.",
                [nameof(LogFindingSeverity.Low)] = "Data-quality or minor anomaly such as contradictory fields in a record.",
                [nameof(LogFindingSeverity.Info)] = "Informational parsing, timestamp, malformed-record, or untrusted-directive notice."
            },
            RecommendedInvestigationSteps = allSteps,
            UncertaintiesAndLimitations = new List<string>
            {
                "Analysis is strictly read-only on user-provided text; no host logs, network state, or live accounts were accessed.",
                "Rule thresholds are batch-level heuristics (3+ repeated failures, 2+ failures before success) and may produce false positives on normal operational noise.",
                "Syslog timestamps omit year; current UTC year is assumed solely for within-batch ordering.",
                "Directive quarantine detects known explicit override prefixes only and does not guarantee detection of all obfuscated log-injection strings."
            },
            RelevantKnowledgeBaseReferences = allKbRefs
        };

        return new LogAnalysisResult(true, Array.Empty<string>(), report);
    }
}

/// <summary>
/// Wrapper returned by <see cref="SecurityLogAnalystService.Analyze"/>.
/// </summary>
public sealed record LogAnalysisResult(
    bool IsValid,
    IReadOnlyList<string> ValidationErrors,
    LogAnalysisReport? Report);
