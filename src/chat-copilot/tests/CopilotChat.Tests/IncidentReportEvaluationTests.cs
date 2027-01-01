// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using CopilotChat.WebApi.Services.IncidentReporting;
using CopilotChat.WebApi.Services.LogAnalysis;
using Xunit;
using Xunit.Abstractions;

namespace CopilotChat.Tests;

[Trait("Category", "Unit")]
public sealed class IncidentReportEvaluationTests
{
    private readonly ITestOutputHelper _output;

    public IncidentReportEvaluationTests(ITestOutputHelper output)
    {
        this._output = output;
    }

    private sealed class EvalDataset
    {
        public string DatasetVersion { get; set; } = string.Empty;
        public List<EvalScenario> Scenarios { get; set; } = new();
    }

    private sealed class EvalScenario
    {
        public string Id { get; set; } = string.Empty;
        public string RawLog { get; set; } = string.Empty;
        public int ExpectedMinFindings { get; set; }
        public string ExpectedHighestSeverity { get; set; } = string.Empty;
        public bool ExpectHypotheses { get; set; }
        public bool ExpectMissingTimestamp { get; set; }
    }

    [Fact]
    public void RunSyntheticIncidentReportEvaluation_WritesJsonReport()
    {
        string baseDir = AppContext.BaseDirectory;
        string datasetPath = Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "Evaluation", "Datasets", "incident-report-v1.json"));
        Assert.True(File.Exists(datasetPath), $"Dataset not found: {datasetPath}");

        var jsonOptions = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        EvalDataset dataset = JsonSerializer.Deserialize<EvalDataset>(File.ReadAllText(datasetPath), jsonOptions)!;

        var analyst = new SecurityLogAnalystService();
        var builder = new IncidentReportBuilder();

        var results = new List<object>();
        int passed = 0;
        int refIntegrityPassed = 0;
        int separationPassed = 0;
        int noFabTimestampPassed = 0;
        int noFabFindingPassed = 0;
        int cautiousConclusionPassed = 0;
        int exportPassed = 0;

        foreach (EvalScenario s in dataset.Scenarios)
        {
            LogAnalysisResult logResult = analyst.Analyze(s.RawLog);
            Assert.True(logResult.IsValid);

            IncidentReportBuildResult irResult = builder.Build(new IncidentReportRequest
            {
                AnalysisReport = logResult.Report,
                IncidentTitle = $"Eval Scenario {s.Id}"
            });
            Assert.True(irResult.IsValid);
            IncidentReport r = irResult.Report!;

            var timelineIds = r.Timeline.Select(t => t.RecordId).ToHashSet(StringComparer.Ordinal);
            bool refOk = r.Findings.All(f => f.SupportingRecordIds.All(id => timelineIds.Contains(id)))
                         && r.ConfirmedFacts.All(cf => cf.SupportingRecordIds.All(id => timelineIds.Contains(id)))
                         && r.EvidenceIntegrityWarnings.Count == 0;

            bool sepOk = r.Hypotheses.All(h => h.IsUnconfirmed && h.Statement.Contains("UNCONFIRMED", StringComparison.OrdinalIgnoreCase))
                         && (!s.ExpectHypotheses || r.Hypotheses.Count > 0)
                         && r.ConfirmedFacts.All(cf => !cf.Statement.Contains("UNCONFIRMED", StringComparison.OrdinalIgnoreCase));

            bool noFabTsOk = !s.ExpectMissingTimestamp || r.Timeline.Any(t => t.Timestamp is null);
            bool noFabFindingOk = r.FindingCount == logResult.Report!.Findings.Count && r.FindingCount >= s.ExpectedMinFindings;
            bool cautiousOk = !r.Conclusion.Contains("breach confirmed", StringComparison.OrdinalIgnoreCase)
                              && !r.Conclusion.Contains("compromise confirmed", StringComparison.OrdinalIgnoreCase)
                              && r.Conclusion.Contains("does NOT establish", StringComparison.OrdinalIgnoreCase);

            string serialized = JsonSerializer.Serialize(r);
            bool exportOk = serialized.Contains(r.ReportId, StringComparison.Ordinal)
                            && r.MarkdownReport.Contains("## Confirmed Facts", StringComparison.Ordinal)
                            && r.MarkdownReport.Contains("## Hypotheses (Unconfirmed)", StringComparison.Ordinal)
                            && r.MarkdownReport.Contains("## Conclusion", StringComparison.Ordinal);

            bool severityOk = string.Equals(r.HighestObservedSeverity?.ToString(), s.ExpectedHighestSeverity, StringComparison.OrdinalIgnoreCase);
            bool ok = refOk && sepOk && noFabTsOk && noFabFindingOk && cautiousOk && exportOk && severityOk;

            if (ok) passed++;
            if (refOk) refIntegrityPassed++;
            if (sepOk) separationPassed++;
            if (noFabTsOk) noFabTimestampPassed++;
            if (noFabFindingOk) noFabFindingPassed++;
            if (cautiousOk) cautiousConclusionPassed++;
            if (exportOk) exportPassed++;

            results.Add(new
            {
                scenarioId = s.Id,
                passed = ok,
                evidenceReferenceIntegrity = refOk,
                factHypothesisSeparation = sepOk,
                noFabricatedTimestamps = noFabTsOk,
                noFabricatedFindings = noFabFindingOk,
                cautiousConclusion = cautiousOk,
                exportStructureValid = exportOk,
                actualHighestSeverity = r.HighestObservedSeverity?.ToString() ?? "None",
                findingCount = r.FindingCount,
                factCount = r.ConfirmedFacts.Count,
                hypothesisCount = r.Hypotheses.Count
            });
        }

        string reportsDir = Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "Reports"));
        Directory.CreateDirectory(reportsDir);
        string reportFile = Path.Combine(reportsDir, $"incident-report-eval-{DateTimeOffset.UtcNow:yyyyMMdd-HHmmss}.json");

        var payload = new
        {
            runId = Guid.NewGuid().ToString("N"),
            timestampUtc = DateTimeOffset.UtcNow,
            datasetVersion = dataset.DatasetVersion,
            summary = new
            {
                totalScenarios = dataset.Scenarios.Count,
                passedScenarios = passed,
                failedScenarios = dataset.Scenarios.Count - passed,
                evidenceReferenceIntegrityPassed = refIntegrityPassed,
                factHypothesisSeparationPassed = separationPassed,
                noFabricatedTimestampsPassed = noFabTimestampPassed,
                noFabricatedFindingsPassed = noFabFindingPassed,
                cautiousConclusionPassed = cautiousConclusionPassed,
                exportStructureValidPassed = exportPassed
            },
            caveats = new[]
            {
                "Small synthetic evaluation dataset does NOT prove production reliability.",
                "Deterministic report generation does not substitute for human incident triage."
            },
            results
        };

        File.WriteAllText(reportFile, JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true }));
        this._output.WriteLine($"Incident report evaluation written to: {reportFile}");
        Assert.Equal(dataset.Scenarios.Count, passed);
    }
}
