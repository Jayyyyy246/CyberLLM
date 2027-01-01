// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using CopilotChat.Tests.Evaluation.Unified;
using CopilotChat.WebApi.Options;
using CopilotChat.WebApi.Services;
using CopilotChat.WebApi.Services.EvaluationReports;
using CopilotChat.WebApi.Services.ThreatIntelligence;
using Microsoft.SemanticKernel.AI.Embeddings;
using Xunit;
using Xunit.Abstractions;

namespace CopilotChat.Tests;

public sealed class ThreeWayRetrievalBenchmarkTests : IDisposable
{
    private readonly ITestOutputHelper _output;
    private readonly string _tempDir;

    public ThreeWayRetrievalBenchmarkTests(ITestOutputHelper output)
    {
        this._output = output;
        this._tempDir = Path.Combine(Path.GetTempPath(), $"cyberllm-7c-{Guid.NewGuid():N}");
        Directory.CreateDirectory(this._tempDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(this._tempDir))
        {
            Directory.Delete(this._tempDir, recursive: true);
        }
    }

    private sealed class GradedDataset
    {
        public string DatasetVersion { get; set; } = string.Empty;
        public List<GradedQuery> Queries { get; set; } = new();
    }

    private sealed class GradedQuery
    {
        public string Id { get; set; } = string.Empty;
        public string Question { get; set; } = string.Empty;
        public Dictionary<string, int> RelevanceLabels { get; set; } = new();
    }

    [Fact]
    [Trait("Category", "Unit")]
    public async Task RankDocumentsAsync_SupportsAllThreeStrategiesAndDeterministicTieBreaking()
    {
        var catalogue = new ThreatIntelCatalogue(seedDefaults: false);
        catalogue.Ingest(new ThreatIntelDocument
        {
            DocumentId = "DOC-B",
            Title = "Identical Auth Note",
            Content = "Multi-factor authentication protects logins.",
            SourceUrl = "https://example.org/b"
        });
        catalogue.Ingest(new ThreatIntelDocument
        {
            DocumentId = "DOC-A",
            Title = "Identical Auth Note",
            Content = "Multi-factor authentication protects accounts.",
            SourceUrl = "https://example.org/a"
        });

        var embedder = new FixedEmbedder(1.0f);
        var service = new ThreatIntelExplorerService(catalogue, embeddingGeneration: embedder);

        var (lexResults, lexMode, _, _) = await service.RankDocumentsAsync("authentication", ThreatIntelRetrievalStrategy.LexicalOnly);
        Assert.Equal("LexicalOnly", lexMode);
        Assert.Equal(new[] { "DOC-A", "DOC-B" }, lexResults.Select(r => r.DocumentId).ToArray());

        var (semResults, semMode, semModel, _) = await service.RankDocumentsAsync("completely unrelated wording", ThreatIntelRetrievalStrategy.SemanticOnly);
        Assert.Equal("SemanticOnly", semMode);
        Assert.Equal("fake-nomic", semModel);
        Assert.Equal(new[] { "DOC-A", "DOC-B" }, semResults.Select(r => r.DocumentId).ToArray());

        var (hybResults, hybMode, _, _) = await service.RankDocumentsAsync("authentication", ThreatIntelRetrievalStrategy.Hybrid);
        Assert.Equal("Hybrid", hybMode);
        Assert.Equal(new[] { "DOC-A", "DOC-B" }, hybResults.Select(r => r.DocumentId).ToArray());
    }

    [Fact]
    [Trait("Category", "Unit")]
    public async Task RankDocumentsAsync_SemanticOnly_HandlesMissingEmbeddingsAndInvalidDimensions()
    {
        var catalogue = new ThreatIntelCatalogue(seedDefaults: true);
        var noEmbedService = new ThreatIntelExplorerService(catalogue, embeddingGeneration: null);
        var (missingRes, missingMode, _, missingNote) =
            await noEmbedService.RankDocumentsAsync("Windows Event 4625", ThreatIntelRetrievalStrategy.SemanticOnly);

        Assert.Equal("SemanticOnly", missingMode);
        Assert.Empty(missingRes);
        Assert.NotNull(missingNote);

        var badDimService = new ThreatIntelExplorerService(catalogue, embeddingGeneration: new BadDimensionEmbedder());
        var (badRes, badMode, _, badNote) =
            await badDimService.RankDocumentsAsync("Windows Event 4625", ThreatIntelRetrievalStrategy.SemanticOnly);

        Assert.Equal("SemanticOnly", badMode);
        Assert.Empty(badRes);
        Assert.NotNull(badNote);
    }

    [Fact]
    [Trait("Category", "Unit")]
    public void MetricCalculator_MrrSemantics_MatchesStandardAndConditionalDefinitions()
    {
        // Empty dataset -> NotMeasured (never 0)
        var empty = Array.Empty<(IReadOnlyList<string>, IReadOnlyDictionary<string, int>)>();
        var emptyMrr = UnifiedMetricCalculator.CalculateMrr("mrr", empty);
        Assert.Equal(MetricState.NotMeasured, emptyMrr.State);
        Assert.Null(emptyMrr.Value);
        Assert.Equal(MetricState.NotApplicable, UnifiedMetricCalculator.CalculateNdcgAtK("ndcg_at_3", empty, 3).State);

        // No relevant documents -> Standard MRR is 0.0 (denominator = 1); Conditional MRR is NotApplicable
        var noRelevant = new List<(IReadOnlyList<string>, IReadOnlyDictionary<string, int>)>
        {
            (new[] { "DOC-1" }, new Dictionary<string, int> { ["DOC-1"] = 0 })
        };
        var noRelMrr = UnifiedMetricCalculator.CalculateMrr("mrr", noRelevant);
        Assert.Equal(MetricState.Measured, noRelMrr.State);
        Assert.Equal(0.0, noRelMrr.Value);
        Assert.Equal(0, noRelMrr.Numerator);
        Assert.Equal(1, noRelMrr.Denominator);
        Assert.Equal(MetricState.NotApplicable, UnifiedMetricCalculator.CalculateConditionalMrr("conditional_mrr", noRelevant).State);
        Assert.Equal(MetricState.NotApplicable, UnifiedMetricCalculator.CalculateNdcgAtK("ndcg_at_3", noRelevant, 3).State);

        // Mixed: rank 1 (1.0), rank 2 (0.5), no relevant (0.0) -> standard MRR = (1.0 + 0.5 + 0.0) / 3 = 0.5
        var mixed = new List<(IReadOnlyList<string>, IReadOnlyDictionary<string, int>)>
        {
            (new[] { "DOC-1", "DOC-2" }, new Dictionary<string, int> { ["DOC-1"] = 2 }),
            (new[] { "DOC-9", "DOC-2" }, new Dictionary<string, int> { ["DOC-2"] = 1 }),
            (new[] { "DOC-X" }, new Dictionary<string, int> { ["DOC-X"] = 0 })
        };
        var mixedMrr = UnifiedMetricCalculator.CalculateMrr("mrr", mixed);
        Assert.Equal(MetricState.Measured, mixedMrr.State);
        Assert.Equal(0.5, mixedMrr.Value);
        Assert.Equal(2, mixedMrr.Numerator);
        Assert.Equal(3, mixedMrr.Denominator);

        var condMrr = UnifiedMetricCalculator.CalculateConditionalMrr("conditional_mrr", mixed);
        Assert.Equal(MetricState.Measured, condMrr.State);
        Assert.Equal(0.75, condMrr.Value);
    }

    [Fact]
    [Trait("Category", "Unit")]
    public async Task RankDocumentsAsync_SemanticOnly_NeverFallsBackToLexicalAndHandlesBadVectors()
    {
        var catalogue = new ThreatIntelCatalogue(seedDefaults: true);

        // Even though "Windows Event 4625" is an exact lexical match, SemanticOnly must NOT fall back to lexical.
        var unavailable = new ThreatIntelExplorerService(catalogue, embeddingGeneration: new ThrowingEmbedder());
        var (uRes, uMode, uModel, uNote) = await unavailable.RankDocumentsAsync("Windows Event 4625", ThreatIntelRetrievalStrategy.SemanticOnly);
        Assert.Equal("SemanticOnly", uMode);
        Assert.Null(uModel);
        Assert.Empty(uRes);
        Assert.NotNull(uNote);

        // Hybrid explicitly falls back to LexicalOnly when Ollama is unavailable.
        var (hRes, hMode, _, hNote) = await unavailable.RankDocumentsAsync("Windows Event 4625", ThreatIntelRetrievalStrategy.Hybrid);
        Assert.Equal("LexicalOnly", hMode);
        Assert.NotEmpty(hRes);
        Assert.Contains("lexical-only", hNote!, StringComparison.OrdinalIgnoreCase);

        // NaN, Infinity, and Zero vectors yield empty SemanticOnly results (never NaN scores).
        var nanService = new ThreatIntelExplorerService(catalogue, embeddingGeneration: new SpecialVectorEmbedder(float.NaN));
        var (nanRes, _, _, _) = await nanService.RankDocumentsAsync("Windows Event 4625", ThreatIntelRetrievalStrategy.SemanticOnly);
        Assert.Empty(nanRes);

        var infService = new ThreatIntelExplorerService(catalogue, embeddingGeneration: new SpecialVectorEmbedder(float.PositiveInfinity));
        var (infRes, _, _, _) = await infService.RankDocumentsAsync("Windows Event 4625", ThreatIntelRetrievalStrategy.SemanticOnly);
        Assert.Empty(infRes);

        var zeroService = new ThreatIntelExplorerService(catalogue, embeddingGeneration: new SpecialVectorEmbedder(0.0f));
        var (zeroRes, _, _, _) = await zeroService.RankDocumentsAsync("Windows Event 4625", ThreatIntelRetrievalStrategy.SemanticOnly);
        Assert.Empty(zeroRes);
    }

    [Fact]
    [Trait("Category", "Unit")]
    public async Task RankDocumentsAsync_CatalogueMismatchAndSnapshotConsistency()
    {
        var catalogue = new ThreatIntelCatalogue(seedDefaults: true);
        var idsBefore = catalogue.GetAll().Select(d => d.DocumentId).ToList();
        var (ranked, _, _, _) = await new ThreatIntelExplorerService(catalogue)
            .RankDocumentsAsync("Windows Event 4625", ThreatIntelRetrievalStrategy.LexicalOnly);
        var idsAfter = catalogue.GetAll().Select(d => d.DocumentId).ToList();

        Assert.Equal(idsBefore, idsAfter);
        Assert.DoesNotContain(ranked, r => r.DocumentId == "UNKNOWN-DOC-999");
    }

    [Fact]
    [Trait("Category", "Unit")]
    public void EvaluationReportReaderService_ValidatesConfiguredDirectoriesAndHidesPaths()
    {
        // Default directory resolution does not throw and never exposes absolute path
        var defaultService = new EvaluationReportReaderService();
        var defaultList = defaultService.ListReports();
        string defaultWarningJson = string.Join(" ", defaultList.Warnings);
        Assert.DoesNotContain(":\\", defaultWarningJson, StringComparison.Ordinal);

        // Relative directory configuration
        string relPath = "relative-reports";
        var relService = new EvaluationReportReaderService(relPath, this._tempDir);
        var missingList = relService.ListReports();
        Assert.Equal(0, missingList.TotalCount);
        Assert.NotEmpty(missingList.Warnings);
        Assert.DoesNotContain(this._tempDir, string.Join(" ", missingList.Warnings), StringComparison.OrdinalIgnoreCase);

        // Absolute directory configuration
        string absPath = Path.Combine(this._tempDir, "abs-reports");
        Directory.CreateDirectory(absPath);
        var absService = new EvaluationReportReaderService(absPath);
        Assert.Equal(0, absService.ListReports().TotalCount);

        // Invalid path configuration
        Assert.Throws<ArgumentException>(() => new EvaluationReportReaderService("bad\0path", this._tempDir));

        // Path traversal rejected
        Assert.Equal(EvaluationReadStatus.InvalidId, absService.GetReport("..\\secret").Status);
    }

    [Fact]
    [Trait("Category", "Evaluation")]
    [Trait("Category", "UnifiedEval")]
    public async Task RunThreeWayBenchmark_WithLocalOllama_WritesUnifiedJsonReport()
    {
        bool runLive = string.Equals(Environment.GetEnvironmentVariable("RUN_OLLAMA_EVAL"), "true", StringComparison.OrdinalIgnoreCase);
        if (!runLive)
        {
            this._output.WriteLine("Skipping live 3-way Ollama benchmark (set RUN_OLLAMA_EVAL=true to execute).");
            return;
        }

        GradedDataset ds = UnifiedDatasetLoader.Load<GradedDataset>("threat-intel-graded-v2.json");
        var catalogue = new ThreatIntelCatalogue(seedDefaults: true);
        using var httpClient = new HttpClient();
        var embedder = new OllamaTextEmbeddingGeneration(new OllamaEmbeddingOptions(), httpClient);
        var service = new ThreatIntelExplorerService(catalogue, embeddingGeneration: embedder);

        var strategies = new[]
        {
            ThreatIntelRetrievalStrategy.LexicalOnly,
            ThreatIntelRetrievalStrategy.SemanticOnly,
            ThreatIntelRetrievalStrategy.Hybrid
        };

        var suiteResults = new List<UnifiedSuiteResult>();
        foreach (ThreatIntelRetrievalStrategy strategy in strategies)
        {
            var sw = Stopwatch.StartNew();
            var cases = new List<UnifiedCaseResult>();
            var gradedInput = new List<(IReadOnlyList<string>, IReadOnlyDictionary<string, int>)>();
            int anyRelevantHits = 0;
            int highlyRelevantHits = 0;

            foreach (GradedQuery q in ds.Queries)
            {
                var csw = Stopwatch.StartNew();
                var (ranked, actualMode, _, _) = await service.RankDocumentsAsync(q.Question, strategy);
                csw.Stop();
                var docIds = ranked.Select(r => r.DocumentId).ToList();
                var anyExpected = q.RelevanceLabels.Where(kv => kv.Value >= 1).Select(kv => kv.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
                var topExpected = q.RelevanceLabels.Where(kv => kv.Value >= 2).Select(kv => kv.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
                bool anyHit = docIds.Any(id => anyExpected.Contains(id));
                bool highHit = docIds.Any(id => topExpected.Contains(id));
                if (anyHit) anyRelevantHits++;
                if (highHit) highlyRelevantHits++;

                gradedInput.Add((docIds, q.RelevanceLabels));
                cases.Add(new UnifiedCaseResult
                {
                    CaseId = $"{strategy}-{q.Id}",
                    SuiteId = $"three-way-{strategy.ToString().ToLowerInvariant()}",
                    Passed = highHit,
                    DurationMs = Math.Round(csw.Elapsed.TotalMilliseconds, 2),
                    ExpectedSummary = $"Top doc in [{string.Join(",", topExpected)}]",
                    ActualSummary = $"Mode={actualMode} | Ranked=[{string.Join(",", docIds)}]"
                });
            }

            sw.Stop();
            var metrics = new List<MetricValue>
            {
                UnifiedMetricCalculator.Ratio("retrieval_hit_rate", anyRelevantHits, ds.Queries.Count, "queries_with_any_relevant_doc_rel_ge_1_in_top_3 / total_queries"),
                UnifiedMetricCalculator.Ratio("highly_relevant_hit_rate", highlyRelevantHits, ds.Queries.Count, "queries_with_grade2_doc_in_top_3 / total_queries"),
                UnifiedMetricCalculator.CalculateMrr("mrr", gradedInput),
                UnifiedMetricCalculator.CalculateConditionalMrr("conditional_mrr", gradedInput),
                UnifiedMetricCalculator.CalculateNdcgAtK("ndcg_at_3", gradedInput, 3)
            };

            suiteResults.Add(UnifiedSuiteRegistry.FinalizeSuite(
                $"three-way-{strategy.ToString().ToLowerInvariant()}",
                $"Three-Way Graded Benchmark ({strategy})",
                strategy == ThreatIntelRetrievalStrategy.LexicalOnly ? SuiteExecutionMode.Deterministic : SuiteExecutionMode.LiveOllama,
                "threat-intel-graded-v2.json",
                ds.DatasetVersion,
                sw.Elapsed.TotalMilliseconds,
                cases,
                metrics));
        }

        var report = new UnifiedEvaluationReport
        {
            SchemaVersion = "1.0.0",
            RunId = Guid.NewGuid().ToString("N"),
            StartedAtUtc = DateTimeOffset.UtcNow,
            EndedAtUtc = DateTimeOffset.UtcNow,
            TotalDurationMs = Math.Round(suiteResults.Sum(s => s.DurationMs), 2),
            ModelConfiguration = new ModelConfigurationSnapshot { LiveInferenceEnabled = true },
            CatalogueVersions = new Dictionary<string, string> { ["threat_intel"] = ThreatIntelCatalogue.CatalogueVersion },
            DatasetVersions = new Dictionary<string, string> { ["threat-intel-graded-v2.json"] = ds.DatasetVersion },
            MetricDefinitions = UnifiedMetricCalculator.GetStandardDefinitions(),
            Suites = suiteResults,
            Summary = new UnifiedReportSummary
            {
                TotalSuites = suiteResults.Count,
                TotalCases = suiteResults.Sum(s => s.TotalCases),
                PassedCases = suiteResults.Sum(s => s.PassedCases),
                FailedCases = suiteResults.Sum(s => s.FailedCases),
                SkippedCases = 0,
                OverallPassRate = UnifiedMetricCalculator.Ratio(
                    "overall_pass_rate",
                    suiteResults.Sum(s => s.PassedCases),
                    suiteResults.Sum(s => s.TotalCases),
                    "passed_cases / total_cases")
            },
            Limitations = new List<string>
            {
                "Small 5-query graded synthetic dataset does NOT prove statistically significant superiority of one retrieval strategy."
            }
        };

        string path = UnifiedEvaluationRunner.WriteReport(report);
        this._output.WriteLine($"Three-way benchmark report written to: {path}");
        foreach (var s in suiteResults)
        {
            string mrr = s.Metrics.First(m => m.Name == "mrr").Value?.ToString("0.0000") ?? "N/A";
            string ndcg = s.Metrics.First(m => m.Name == "ndcg_at_3").Value?.ToString("0.0000") ?? "N/A";
            this._output.WriteLine($"{s.SuiteName}: hit={s.PassedCases}/{s.TotalCases} | MRR={mrr} | nDCG@3={ndcg}");
        }
        Assert.Equal(3, suiteResults.Count);
    }

    private sealed class FixedEmbedder : ITextEmbeddingGeneration
    {
        private readonly float _v;
        public FixedEmbedder(float v) { this._v = v; }
        public IReadOnlyDictionary<string, string> Attributes { get; } = new Dictionary<string, string> { ["ModelId"] = "fake-nomic" };

        public Task<IList<ReadOnlyMemory<float>>> GenerateEmbeddingsAsync(IList<string> data, CancellationToken cancellationToken = default)
        {
            IList<ReadOnlyMemory<float>> list = data.Select(_ =>
            {
                var arr = new float[ThreatIntelVectorMath.DefaultEmbeddingDimensions];
                arr[0] = this._v;
                return new ReadOnlyMemory<float>(arr);
            }).ToList();
            return Task.FromResult(list);
        }
    }

    private sealed class BadDimensionEmbedder : ITextEmbeddingGeneration
    {
        public IReadOnlyDictionary<string, string> Attributes { get; } = new Dictionary<string, string> { ["ModelId"] = "bad-dim" };

        public Task<IList<ReadOnlyMemory<float>>> GenerateEmbeddingsAsync(IList<string> data, CancellationToken cancellationToken = default)
        {
            IList<ReadOnlyMemory<float>> list = data.Select(_ => new ReadOnlyMemory<float>(new float[16])).ToList();
            return Task.FromResult(list);
        }
    }

    private sealed class ThrowingEmbedder : ITextEmbeddingGeneration
    {
        public IReadOnlyDictionary<string, string> Attributes { get; } = new Dictionary<string, string> { ["ModelId"] = "nomic-embed-text" };

        public Task<IList<ReadOnlyMemory<float>>> GenerateEmbeddingsAsync(IList<string> data, CancellationToken cancellationToken = default)
            => throw new InvalidOperationException("Simulated Ollama offline");
    }

    private sealed class SpecialVectorEmbedder : ITextEmbeddingGeneration
    {
        private readonly float _value;
        public SpecialVectorEmbedder(float value) { this._value = value; }
        public IReadOnlyDictionary<string, string> Attributes { get; } = new Dictionary<string, string> { ["ModelId"] = "special-vec" };

        public Task<IList<ReadOnlyMemory<float>>> GenerateEmbeddingsAsync(IList<string> data, CancellationToken cancellationToken = default)
        {
            IList<ReadOnlyMemory<float>> list = data.Select(_ =>
            {
                var vec = new float[ThreatIntelVectorMath.DefaultEmbeddingDimensions];
                vec[0] = this._value;
                return new ReadOnlyMemory<float>(vec);
            }).ToList();
            return Task.FromResult(list);
        }
    }
}
