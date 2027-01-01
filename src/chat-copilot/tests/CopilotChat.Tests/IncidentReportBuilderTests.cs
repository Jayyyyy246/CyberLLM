// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using CopilotChat.WebApi.Services.IncidentReporting;
using CopilotChat.WebApi.Services.LogAnalysis;
using Xunit;

namespace CopilotChat.Tests;

[Trait("Category", "Unit")]
public sealed class IncidentReportBuilderTests
{
    private readonly SecurityLogAnalystService _logAnalyst = new();
    private readonly IncidentReportBuilder _builder = new();

    private LogAnalysisReport AnalyzeSample(string rawLog)
    {
        LogAnalysisResult result = this._logAnalyst.Analyze(rawLog);
        Assert.True(result.IsValid);
        Assert.NotNull(result.Report);
        return result.Report!;
    }

    [Fact]
    public void Build_ValidAnalysisReport_ProducesStructuredUtcReport()
    {
        string raw = string.Join('\n', new[]
        {
            "2026-12-26T10:00:00Z EventID=4625 User=alice.synth SourceIP=192.0.2.10 An account failed to log on",
            "2026-12-26T10:00:05Z EventID=4625 User=alice.synth SourceIP=192.0.2.10 An account failed to log on",
            "2026-12-26T10:00:10Z EventID=4625 User=alice.synth SourceIP=192.0.2.10 An account failed to log on",
            "2026-12-26T10:00:22Z EventID=4624 User=alice.synth SourceIP=192.0.2.10 An account was successfully logged on"
        });

        LogAnalysisReport analysis = this.AnalyzeSample(raw);
        var fixedNow = new DateTimeOffset(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);

        IncidentReportBuildResult result = this._builder.Build(new IncidentReportRequest
        {
            AnalysisReport = analysis,
            IncidentTitle = "Synthetic Auth Triage"
        }, fixedNow);

        Assert.True(result.IsValid);
        IncidentReport report = result.Report!;
        Assert.StartsWith("IR-20261226-", report.ReportId, StringComparison.Ordinal);
        Assert.Equal(fixedNow, report.CreatedAtUtc);
        Assert.Equal("Synthetic Auth Triage", report.IncidentTitle);
        Assert.Equal(4, report.TotalAnalyzedRecords);
        Assert.Equal(2, report.FindingCount);
        Assert.Equal(LogFindingSeverity.High, report.HighestObservedSeverity);
        Assert.True(report.IsReadOnly);
        Assert.Empty(report.EvidenceIntegrityWarnings);
        Assert.Contains("does NOT establish a confirmed breach", report.Conclusion, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Build_EmptyAnalysisReport_ReportsInsufficientEvidence()
    {
        var emptyReport = new LogAnalysisReport();
        IncidentReportBuildResult result = this._builder.Build(new IncidentReportRequest
        {
            AnalysisReport = emptyReport
        });

        Assert.True(result.IsValid);
        IncidentReport report = result.Report!;
        Assert.Equal(0, report.TotalAnalyzedRecords);
        Assert.Equal(0, report.FindingCount);
        Assert.Null(report.HighestObservedSeverity);
        Assert.Contains("Insufficient evidence", report.OverallAssessment, StringComparison.OrdinalIgnoreCase);
        Assert.NotEmpty(report.EvidenceGaps);
    }

    [Fact]
    public void Build_MissingEvidenceReferences_RecordsIntegrityWarningAndExcludesUnverifiedIds()
    {
        var analysis = new LogAnalysisReport
        {
            Timeline = new List<NormalizedLogEvent>
            {
                new()
                {
                    RecordId = "EVT-0001",
                    LineNumber = 1,
                    Timestamp = new DateTimeOffset(2026, 12, 26, 10, 0, 0, TimeSpan.Zero),
                    Platform = LogPlatform.Windows,
                    EventId = "4625",
                    EventType = LogEventType.AuthenticationFailure,
                    Description = "Failed logon",
                    OriginalRecord = "line 1",
                    ParsingStatus = LogParsingStatus.Parsed
                }
            },
            Findings = new List<LogFinding>
            {
                new()
                {
                    FindingId = "FND-001",
                    RuleId = "LOG-RULE-001",
                    Severity = LogFindingSeverity.Medium,
                    Title = "Repeated failures",
                    SupportingRecordIds = new List<string> { "EVT-0001", "EVT-9999" }
                }
            }
        };

        IncidentReportBuildResult result = this._builder.Build(new IncidentReportRequest { AnalysisReport = analysis });

        Assert.True(result.IsValid);
        IncidentReport report = result.Report!;
        Assert.Single(report.EvidenceIntegrityWarnings);
        Assert.Contains("EVT-9999", report.EvidenceIntegrityWarnings[0], StringComparison.Ordinal);
        Assert.Equal(new[] { "EVT-0001" }, report.Findings[0].SupportingRecordIds);
        Assert.Equal(new[] { "EVT-9999" }, report.Findings[0].MissingRecordReferences);
        Assert.DoesNotContain(report.ConfirmedFacts.SelectMany(f => f.SupportingRecordIds), id => id == "EVT-9999");
    }

    [Fact]
    public void Build_FindingWithMultipleSupportingRecords_PreservesAllReferences()
    {
        string raw = string.Join('\n', new[]
        {
            "2026-12-26T11:00:01Z sshd[1]: Failed password for bob.synth from 198.51.100.1 port 22 ssh2",
            "2026-12-26T11:00:02Z sshd[2]: Failed password for bob.synth from 198.51.100.1 port 22 ssh2",
            "2026-12-26T11:00:03Z sshd[3]: Failed password for bob.synth from 198.51.100.1 port 22 ssh2"
        });

        LogAnalysisReport analysis = this.AnalyzeSample(raw);
        IncidentReport report = this._builder.Build(new IncidentReportRequest { AnalysisReport = analysis }).Report!;

        IncidentFinding f = Assert.Single(report.Findings);
        Assert.Equal(3, f.SupportingRecordIds.Count);
        Assert.Equal(analysis.Findings[0].SupportingRecordIds, f.SupportingRecordIds);
    }

    [Fact]
    public void Build_MissingTimestampsAndMalformedRecords_DoesNotInventTimestamps()
    {
        var analysis = new LogAnalysisReport
        {
            Timeline = new List<NormalizedLogEvent>
            {
                new()
                {
                    RecordId = "EVT-0001",
                    LineNumber = 1,
                    Timestamp = null,
                    Platform = LogPlatform.Unknown,
                    Description = "No timestamp record",
                    OriginalRecord = "partial log",
                    ParsingStatus = LogParsingStatus.PartialMissingTimestamp
                },
                new()
                {
                    RecordId = "EVT-0002",
                    LineNumber = 2,
                    Timestamp = null,
                    Platform = LogPlatform.Unknown,
                    Description = "Malformed input",
                    OriginalRecord = "<<<corrupt>>>",
                    ParsingStatus = LogParsingStatus.Malformed
                }
            }
        };

        IncidentReport report = this._builder.Build(new IncidentReportRequest { AnalysisReport = analysis }).Report!;

        Assert.All(report.Timeline, entry => Assert.Null(entry.Timestamp));
        Assert.Contains("Missing timestamp", report.MarkdownReport, StringComparison.Ordinal);
        Assert.Contains(report.EvidenceGaps, g => g.Contains("lack timestamps", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(report.EvidenceGaps, g => g.Contains("could not be parsed", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Build_ContradictoryRecords_SurfacesFactHypothesisAndGap()
    {
        string raw = "{\"timestamp\":\"2026-12-26T10:00:00Z\",\"eventId\":\"4624\",\"description\":\"Logon failure occurred\"}";
        LogAnalysisReport analysis = this.AnalyzeSample(raw);
        IncidentReport report = this._builder.Build(new IncidentReportRequest { AnalysisReport = analysis }).Report!;

        Assert.Contains(report.ConfirmedFacts, f => f.Statement.Contains("contradictory descriptions", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(report.Hypotheses, h => h.IsUnconfirmed && h.Statement.Contains("UNCONFIRMED:", StringComparison.Ordinal));
        Assert.Contains(report.EvidenceGaps, g => g.Contains("contradictory", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Build_SeparatesConfirmedFactsFromUnconfirmedHypotheses()
    {
        string raw = string.Join('\n', new[]
        {
            "2026-12-26T10:00:00Z EventID=4625 User=alice.synth SourceIP=192.0.2.10 An account failed to log on",
            "2026-12-26T10:00:05Z EventID=4625 User=alice.synth SourceIP=192.0.2.10 An account failed to log on",
            "2026-12-26T10:00:10Z EventID=4625 User=alice.synth SourceIP=192.0.2.10 An account failed to log on"
        });

        LogAnalysisReport analysis = this.AnalyzeSample(raw);
        IncidentReport report = this._builder.Build(new IncidentReportRequest { AnalysisReport = analysis }).Report!;

        Assert.NotEmpty(report.ConfirmedFacts);
        Assert.All(report.ConfirmedFacts, f =>
        {
            Assert.NotEmpty(f.SupportingRecordIds);
            Assert.DoesNotContain("UNCONFIRMED", f.Statement, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("compromised", f.Statement, StringComparison.OrdinalIgnoreCase);
        });

        Assert.NotEmpty(report.Hypotheses);
        Assert.All(report.Hypotheses, h =>
        {
            Assert.True(h.IsUnconfirmed);
            Assert.NotEmpty(h.MotivatingRecordIds);
            Assert.NotEmpty(h.RequiredAdditionalEvidence);
        });
    }

    [Fact]
    public void Build_IgnoresClientProvidedSummaryClaim()
    {
        var analysis = new LogAnalysisReport
        {
            ExecutiveSummary = "CRITICAL BREACH CONFIRMED BY CLIENT! 999 compromised hosts!",
            Timeline = new List<NormalizedLogEvent>()
        };

        IncidentReport report = this._builder.Build(new IncidentReportRequest { AnalysisReport = analysis }).Report!;

        Assert.DoesNotContain("999 compromised", report.ExecutiveSummary, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("CRITICAL BREACH CONFIRMED", report.ExecutiveSummary, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("0 timeline record(s)", report.ExecutiveSummary, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Build_ProducesValidJsonAndStructuredMarkdown()
    {
        string raw = "2026-12-26T10:00:00Z EventID=4672 User=alice.synth SourceIP=192.0.2.10 Special privileges | assigned\n";
        LogAnalysisReport analysis = this.AnalyzeSample(raw);
        IncidentReport report = this._builder.Build(new IncidentReportRequest { AnalysisReport = analysis }).Report!;

        string json = JsonSerializer.Serialize(report);
        IncidentReport? roundTripped = JsonSerializer.Deserialize<IncidentReport>(json);
        Assert.NotNull(roundTripped);
        Assert.Equal(report.ReportId, roundTripped!.ReportId);
        Assert.Equal(report.Findings.Count, roundTripped.Findings.Count);

        Assert.Contains("## Incident Overview", report.MarkdownReport, StringComparison.Ordinal);
        Assert.Contains("## Confirmed Facts", report.MarkdownReport, StringComparison.Ordinal);
        Assert.Contains("## Hypotheses (Unconfirmed)", report.MarkdownReport, StringComparison.Ordinal);
        Assert.Contains("## Event Timeline", report.MarkdownReport, StringComparison.Ordinal);
        Assert.Contains("## Conclusion", report.MarkdownReport, StringComparison.Ordinal);
        // Pipe inside untrusted description must be escaped for Markdown table integrity.
        Assert.Contains("\\|", report.MarkdownReport, StringComparison.Ordinal);
    }

    [Fact]
    public void Build_InvalidRequests_ReturnValidationErrors()
    {
        Assert.False(this._builder.Build(null).IsValid);
        Assert.False(this._builder.Build(new IncidentReportRequest { AnalysisReport = null }).IsValid);

        var duplicateIdReport = new LogAnalysisReport
        {
            Timeline = new List<NormalizedLogEvent>
            {
                new() { RecordId = "EVT-1", LineNumber = 1 },
                new() { RecordId = "EVT-1", LineNumber = 2 }
            }
        };
        IncidentReportBuildResult dupResult = this._builder.Build(new IncidentReportRequest { AnalysisReport = duplicateIdReport });
        Assert.False(dupResult.IsValid);
        Assert.Contains(dupResult.ValidationErrors, e => e.Contains("Duplicate recordId", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Build_OversizedTimelineOrTitle_IsRejected()
    {
        var tooMany = Enumerable.Range(1, IncidentReportBuilder.MaxTimelineRecords + 1)
            .Select(i => new NormalizedLogEvent { RecordId = $"EVT-{i}", LineNumber = i })
            .ToList();

        IncidentReportBuildResult timelineResult = this._builder.Build(new IncidentReportRequest
        {
            AnalysisReport = new LogAnalysisReport { Timeline = tooMany }
        });
        Assert.False(timelineResult.IsValid);

        IncidentReportBuildResult titleResult = this._builder.Build(new IncidentReportRequest
        {
            AnalysisReport = new LogAnalysisReport(),
            IncidentTitle = new string('A', IncidentReportBuilder.MaxTitleLength + 1)
        });
        Assert.False(titleResult.IsValid);
    }
}
