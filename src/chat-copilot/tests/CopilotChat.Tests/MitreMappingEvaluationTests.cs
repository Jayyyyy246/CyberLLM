// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using CopilotChat.WebApi.Services.LogAnalysis;
using CopilotChat.WebApi.Services.MitreMapping;
using Xunit;
using Xunit.Abstractions;

namespace CopilotChat.Tests;

[Trait("Category", "Unit")]
public sealed class MitreMappingEvaluationTests
{
    private readonly ITestOutputHelper _output;

    public MitreMappingEvaluationTests(ITestOutputHelper output)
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
        public List<string> ExpectedMappedTechniques { get; set; } = new();
        public List<string> ExpectedInsufficientTechniques { get; set; } = new();
        public bool ExpectUnmappedFindings { get; set; }
    }

    [Fact]
    public void RunSyntheticMitreMappingEvaluation_WritesJsonReport()
    {
        string baseDir = AppContext.BaseDirectory;
        string datasetPath = Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "Evaluation", "Datasets", "mitre-mapping-v1.json"));
        Assert.True(File.Exists(datasetPath), $"Dataset not found: {datasetPath}");

        var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        EvalDataset dataset = JsonSerializer.Deserialize<EvalDataset>(File.ReadAllText(datasetPath), options)!;

        var analyst = new SecurityLogAnalystService();
        var mapper = new MitreMappingService();

        var results = new List<object>();
        int passed = 0;

        foreach (EvalScenario s in dataset.Scenarios)
        {
            LogAnalysisResult logResult = analyst.Analyze(s.RawLog);
            Assert.True(logResult.IsValid);

            MitreMappingBuildResult mapResult = mapper.Map(new MitreMappingRequest { AnalysisReport = logResult.Report });
            Assert.True(mapResult.IsValid);
            MitreMappingResult r = mapResult.Result!;

            var timelineIds = logResult.Report!.Timeline.Select(t => t.RecordId).ToHashSet(StringComparer.Ordinal);
            var actualMapped = r.Mappings.Select(m => m.TechniqueId).OrderBy(x => x, StringComparer.Ordinal).ToList();
            var actualInsufficient = r.InsufficientEvidenceMappings.Select(m => m.TechniqueId).OrderBy(x => x, StringComparer.Ordinal).ToList();
            var expectedMapped = s.ExpectedMappedTechniques.OrderBy(x => x, StringComparer.Ordinal).ToList();
            var expectedInsufficient = s.ExpectedInsufficientTechniques.OrderBy(x => x, StringComparer.Ordinal).ToList();

            bool mappedOk = actualMapped.SequenceEqual(expectedMapped, StringComparer.OrdinalIgnoreCase);
            bool insuffOk = actualInsufficient.SequenceEqual(expectedInsufficient, StringComparer.OrdinalIgnoreCase);
            bool unmappedOk = !s.ExpectUnmappedFindings || r.UnmappedFindings.Count > 0;
            bool refsOk = r.Mappings.Concat(r.InsufficientEvidenceMappings)
                .All(m => m.SupportingRecordIds.All(id => timelineIds.Contains(id)));
            bool urlsOk = r.Mappings.Concat(r.InsufficientEvidenceMappings)
                .All(m => m.ReferenceUrl.StartsWith("https://attack.mitre.org/techniques/", StringComparison.Ordinal));
            bool noOverclaimOk = r.Mappings.Concat(r.InsufficientEvidenceMappings)
                .All(m => !m.MappingRationale.Contains("confirmed compromise", StringComparison.OrdinalIgnoreCase)
                          && !m.MappingRationale.Contains("attribution confirmed", StringComparison.OrdinalIgnoreCase));

            bool ok = mappedOk && insuffOk && unmappedOk && refsOk && urlsOk && noOverclaimOk && r.EvidenceIntegrityWarnings.Count == 0;
            if (ok) passed++;

            results.Add(new
            {
                scenarioId = s.Id,
                passed = ok,
                mappedMatch = mappedOk,
                insufficientMatch = insuffOk,
                unmappedCheck = unmappedOk,
                evidenceRefsValid = refsOk,
                officialUrlsValid = urlsOk,
                noOverclaim = noOverclaimOk,
                actualMapped,
                actualInsufficient,
                unmappedCount = r.UnmappedFindings.Count
            });
        }

        string reportsDir = Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "Reports"));
        Directory.CreateDirectory(reportsDir);
        string reportFile = Path.Combine(reportsDir, $"mitre-mapping-eval-{DateTimeOffset.UtcNow:yyyyMMdd-HHmmss}.json");

        var payload = new
        {
            runId = Guid.NewGuid().ToString("N"),
            timestampUtc = DateTimeOffset.UtcNow,
            datasetVersion = dataset.DatasetVersion,
            catalogueVersion = MitreTechniqueCatalogue.Version,
            sourceAttribution = MitreTechniqueCatalogue.Source,
            summary = new
            {
                totalScenarios = dataset.Scenarios.Count,
                passedScenarios = passed,
                failedScenarios = dataset.Scenarios.Count - passed
            },
            caveats = new[]
            {
                "Small synthetic evaluation dataset does NOT guarantee real-world ATT&CK classification accuracy.",
                "Technique associations are defensive triage aids, never proof of adversary execution or attribution."
            },
            results
        };

        File.WriteAllText(reportFile, JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true }));
        this._output.WriteLine($"MITRE mapping evaluation written to: {reportFile}");
        Assert.Equal(dataset.Scenarios.Count, passed);
    }
}
