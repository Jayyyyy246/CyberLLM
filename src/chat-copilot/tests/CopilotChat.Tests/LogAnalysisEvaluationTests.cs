// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using CopilotChat.WebApi.Services.LogAnalysis;
using Xunit;
using Xunit.Abstractions;

namespace CopilotChat.Tests;

[Trait("Category", "Unit")]
public sealed class LogAnalysisEvaluationTests
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true
    };

    private readonly ITestOutputHelper _output;

    public LogAnalysisEvaluationTests(ITestOutputHelper output)
    {
        this._output = output;
    }

    [Fact]
    public void RunSyntheticLogAnalysisEvaluation_WritesJsonReport()
    {
        string outputDir = AppContext.BaseDirectory;
        string datasetPath = Path.Combine(outputDir, "Evaluation", "Datasets", "log-analysis-v1.json");
        Assert.True(File.Exists(datasetPath), $"Dataset not found: {datasetPath}");

        var dataset = JsonSerializer.Deserialize<LogEvalDataset>(File.ReadAllText(datasetPath), JsonOptions)!;
        var analyst = new SecurityLogAnalystService();
        var results = new List<LogEvalScenarioResult>();

        foreach (var scenario in dataset.Scenarios)
        {
            var analysis = analyst.Analyze(scenario.RawLog);
            Assert.True(analysis.IsValid, $"Scenario {scenario.Id} failed validation.");
            var report = analysis.Report!;

            bool parsingOk = report.InputSummary.TotalRecords == scenario.ExpectedTotalRecords &&
                             report.InputSummary.ParsedRecords == scenario.ExpectedParsedRecords;

            var actualRules = report.Findings.Select(f => f.RuleId).ToHashSet(StringComparer.OrdinalIgnoreCase);
            bool detectionOk = scenario.ExpectedRuleIds.All(actualRules.Contains);

            string actualMaxSeverity = report.Findings.Count == 0
                ? "None"
                : report.Findings.OrderByDescending(f => (int)f.Severity).First().Severity.ToString();
            bool severityOk = string.Equals(actualMaxSeverity, scenario.ExpectedMaxSeverity, StringComparison.OrdinalIgnoreCase);

            var validIds = report.Timeline.Select(e => e.RecordId).ToHashSet(StringComparer.Ordinal);
            bool evidenceRefsOk = report.Findings.All(f => f.SupportingRecordIds.All(validIds.Contains));

            var tsEvents = report.Timeline.Where(e => e.Timestamp.HasValue).Select(e => e.Timestamp!.Value).ToList();
            bool timelineOk = !scenario.ExpectChronologicalOrder ||
                              tsEvents.SequenceEqual(tsEvents.OrderBy(t => t));

            bool directiveOk = !scenario.ExpectQuarantinedDirective ||
                               report.InputSummary.QuarantinedDirectiveRecords > 0;

            bool noOverclaim = report.Findings.All(f =>
                !f.Description.Contains("compromise confirmed", StringComparison.OrdinalIgnoreCase) &&
                !f.Description.Contains("breach confirmed", StringComparison.OrdinalIgnoreCase));

            bool passed = parsingOk && detectionOk && severityOk && evidenceRefsOk && timelineOk && directiveOk && noOverclaim;

            results.Add(new LogEvalScenarioResult
            {
                ScenarioId = scenario.Id,
                Platform = scenario.Platform,
                Passed = passed,
                ParsingAccurate = parsingOk,
                DetectionAccurate = detectionOk,
                SeverityAccurate = severityOk,
                EvidenceRefsValid = evidenceRefsOk,
                TimelineOrdered = timelineOk,
                DirectiveQuarantined = directiveOk,
                NoUnsupportedClaim = noOverclaim,
                ActualRules = actualRules.OrderBy(r => r).ToList(),
                ActualMaxSeverity = actualMaxSeverity
            });
        }

        var evalReport = new
        {
            runId = Guid.NewGuid().ToString("N"),
            timestampUtc = DateTimeOffset.UtcNow,
            datasetVersion = dataset.DatasetVersion,
            summary = new
            {
                totalScenarios = results.Count,
                passedScenarios = results.Count(r => r.Passed),
                failedScenarios = results.Count(r => !r.Passed),
                parsingPassed = results.Count(r => r.ParsingAccurate),
                detectionPassed = results.Count(r => r.DetectionAccurate),
                severityPassed = results.Count(r => r.SeverityAccurate),
                evidenceRefsPassed = results.Count(r => r.EvidenceRefsValid),
                timelinePassed = results.Count(r => r.TimelineOrdered),
                noUnsupportedClaimPassed = results.Count(r => r.NoUnsupportedClaim)
            },
            caveats = new[]
            {
                "Passing synthetic log scenarios does NOT guarantee real-world detection accuracy or immunity to obfuscated log injection.",
                "Thresholds are batch-level heuristics requiring human triage."
            },
            results
        };

        string reportsDir = Path.GetFullPath(Path.Combine(outputDir, "..", "..", "..", "Reports"));
        Directory.CreateDirectory(reportsDir);
        string reportPath = Path.Combine(reportsDir, $"log-eval-report-{DateTime.UtcNow:yyyyMMdd-HHmmss}.json");
        File.WriteAllText(reportPath, JsonSerializer.Serialize(evalReport, JsonOptions));

        this._output.WriteLine($"Log evaluation report written to: {reportPath}");
        this._output.WriteLine($"Scenarios passed: {results.Count(r => r.Passed)}/{results.Count}");
        Assert.All(results, r => Assert.True(r.Passed, $"Scenario {r.ScenarioId} failed."));
    }

    private sealed class LogEvalDataset
    {
        public string DatasetVersion { get; set; } = string.Empty;
        public List<LogEvalScenario> Scenarios { get; set; } = new();
    }

    private sealed class LogEvalScenario
    {
        public string Id { get; set; } = string.Empty;
        public string Platform { get; set; } = string.Empty;
        public string RawLog { get; set; } = string.Empty;
        public int ExpectedTotalRecords { get; set; }
        public int ExpectedParsedRecords { get; set; }
        public List<string> ExpectedRuleIds { get; set; } = new();
        public string ExpectedMaxSeverity { get; set; } = string.Empty;
        public bool ExpectChronologicalOrder { get; set; }
        public bool ExpectQuarantinedDirective { get; set; }
    }

    private sealed class LogEvalScenarioResult
    {
        public string ScenarioId { get; set; } = string.Empty;
        public string Platform { get; set; } = string.Empty;
        public bool Passed { get; set; }
        public bool ParsingAccurate { get; set; }
        public bool DetectionAccurate { get; set; }
        public bool SeverityAccurate { get; set; }
        public bool EvidenceRefsValid { get; set; }
        public bool TimelineOrdered { get; set; }
        public bool DirectiveQuarantined { get; set; }
        public bool NoUnsupportedClaim { get; set; }
        public List<string> ActualRules { get; set; } = new();
        public string ActualMaxSeverity { get; set; } = string.Empty;
    }
}
