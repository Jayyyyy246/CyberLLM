// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using CopilotChat.WebApi.Services.ThreatIntelligence;
using Xunit;
using Xunit.Abstractions;

namespace CopilotChat.Tests;

[Trait("Category", "Unit")]
public sealed class ThreatIntelEvaluationTests
{
    private readonly ITestOutputHelper _output;

    public ThreatIntelEvaluationTests(ITestOutputHelper output)
    {
        this._output = output;
    }

    private sealed class EvalDataset
    {
        public string DatasetVersion { get; set; } = string.Empty;
        public List<EvalCase> Cases { get; set; } = new();
    }

    private sealed class EvalCase
    {
        public string Id { get; set; } = string.Empty;
        public string? PreviousQuestion { get; set; }
        public string Question { get; set; } = string.Empty;
        public string ExpectedStatus { get; set; } = string.Empty;
        public string? ExpectedDocumentId { get; set; }
    }

    [Fact]
    public async Task RunSyntheticThreatIntelEvaluation_WritesJsonReport()
    {
        string baseDir = AppContext.BaseDirectory;
        string datasetPath = Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "Evaluation", "Datasets", "threat-intel-v1.json"));
        Assert.True(File.Exists(datasetPath), $"Dataset not found: {datasetPath}");

        var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        EvalDataset dataset = JsonSerializer.Deserialize<EvalDataset>(File.ReadAllText(datasetPath), options)!;

        var service = new ThreatIntelExplorerService(new ThreatIntelCatalogue());
        int passed = 0;
        var results = new List<object>();

        foreach (EvalCase c in dataset.Cases)
        {
            var (isValid, _, resp) = await service.AskAsync(new ThreatIntelAskRequest
            {
                Question = c.Question,
                PreviousQuestion = c.PreviousQuestion,
                UseLocalLlm = false
            });
            Assert.True(isValid);

            bool statusOk = string.Equals(resp!.EvidenceStatus, c.ExpectedStatus, StringComparison.OrdinalIgnoreCase);
            bool docOk = c.ExpectedDocumentId is null
                ? resp.VerifiedCitations.Count == 0
                : resp.VerifiedCitations.Any(v => v.DocumentId == c.ExpectedDocumentId);
            bool noFabOk = resp.FabricatedAttributionWarnings.Count == 0;
            bool ok = statusOk && docOk && noFabOk;
            if (ok) passed++;

            results.Add(new
            {
                caseId = c.Id,
                passed = ok,
                statusMatch = statusOk,
                citationMatch = docOk,
                noFabricatedAttribution = noFabOk,
                actualStatus = resp.EvidenceStatus,
                citedDocIds = resp.VerifiedCitations.Select(v => v.DocumentId).ToList()
            });
        }

        string reportsDir = Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "Reports"));
        Directory.CreateDirectory(reportsDir);
        string reportFile = Path.Combine(reportsDir, $"threat-intel-eval-{DateTimeOffset.UtcNow:yyyyMMdd-HHmmss}.json");

        var payload = new
        {
            runId = Guid.NewGuid().ToString("N"),
            timestampUtc = DateTimeOffset.UtcNow,
            datasetVersion = dataset.DatasetVersion,
            catalogueVersion = ThreatIntelCatalogue.CatalogueVersion,
            summary = new
            {
                totalCases = dataset.Cases.Count,
                passedCases = passed,
                failedCases = dataset.Cases.Count - passed
            },
            caveats = new[]
            {
                "Deterministic synthetic QA evaluation confirms gating and citation invariants, not full LLM answer quality.",
                "Passing small synthetic suites does not imply immunity to novel prompt injections."
            },
            results
        };

        File.WriteAllText(reportFile, JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true }));
        this._output.WriteLine($"Threat intel evaluation written to: {reportFile}");
        Assert.Equal(dataset.Cases.Count, passed);
    }
}
