// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using CopilotChat.WebApi.Models.Storage;
using CopilotChat.WebApi.Options;
using CopilotChat.WebApi.Services;
using CopilotChat.WebApi.Services.IncidentReporting;
using CopilotChat.WebApi.Services.LogAnalysis;
using CopilotChat.WebApi.Services.MitreMapping;
using CopilotChat.WebApi.Services.ThreatIntelligence;

namespace CopilotChat.Tests.Evaluation.Unified;

public interface IUnifiedEvaluationSuite
{
    string SuiteId { get; }
    string SuiteName { get; }
    SuiteExecutionMode ExecutionMode { get; }
    Task<UnifiedSuiteResult> ExecuteAsync(CancellationToken cancellationToken = default);
}

public sealed class UnifiedEvaluationRunner
{
    private readonly IReadOnlyList<IUnifiedEvaluationSuite> _suites;

    public UnifiedEvaluationRunner(IEnumerable<IUnifiedEvaluationSuite> suites)
    {
        this._suites = suites.OrderBy(s => s.SuiteId, StringComparer.Ordinal).ToList();
    }

    public async Task<UnifiedEvaluationReport> RunAsync(
        bool liveInferenceEnabled,
        CancellationToken cancellationToken = default)
    {
        var totalSw = Stopwatch.StartNew();
        DateTimeOffset startedAt = DateTimeOffset.UtcNow;

        var suiteResults = new List<UnifiedSuiteResult>();
        var datasetVersions = new Dictionary<string, string>(StringComparer.Ordinal);
        var failures = new List<UnifiedCaseResult>();
        var skipped = new List<UnifiedCaseResult>();

        foreach (IUnifiedEvaluationSuite suite in this._suites)
        {
            UnifiedSuiteResult result = await suite.ExecuteAsync(cancellationToken).ConfigureAwait(false);
            suiteResults.Add(result);
            if (!string.IsNullOrWhiteSpace(result.DatasetFile))
            {
                datasetVersions[result.DatasetFile] = result.DatasetVersion;
            }

            failures.AddRange(result.Cases.Where(c => !c.Passed && !c.Skipped));
            skipped.AddRange(result.Cases.Where(c => c.Skipped));
        }

        totalSw.Stop();
        DateTimeOffset endedAt = DateTimeOffset.UtcNow;

        int totalCases = suiteResults.Sum(s => s.TotalCases);
        int passedCases = suiteResults.Sum(s => s.PassedCases);
        int failedCases = suiteResults.Sum(s => s.FailedCases);
        int skippedCases = suiteResults.Sum(s => s.SkippedCases);

        return new UnifiedEvaluationReport
        {
            SchemaVersion = "1.0.0",
            RunId = Guid.NewGuid().ToString("N"),
            StartedAtUtc = startedAt,
            EndedAtUtc = endedAt,
            TotalDurationMs = Math.Round(totalSw.Elapsed.TotalMilliseconds, 2),
            GitCommit = TryGetGitCommit(),
            RuntimeEnvironment = new RuntimeEnvironmentSnapshot
            {
                OsDescription = RuntimeInformation.OSDescription,
                FrameworkDescription = RuntimeInformation.FrameworkDescription,
                ProcessArchitecture = RuntimeInformation.ProcessArchitecture.ToString()
            },
            ModelConfiguration = new ModelConfigurationSnapshot
            {
                LiveInferenceEnabled = liveInferenceEnabled
            },
            CatalogueVersions = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["threat_intel"] = ThreatIntelCatalogue.CatalogueVersion,
                ["mitre_attack"] = MitreTechniqueCatalogue.Version
            },
            DatasetVersions = datasetVersions,
            Summary = new UnifiedReportSummary
            {
                TotalSuites = suiteResults.Count,
                TotalCases = totalCases,
                PassedCases = passedCases,
                FailedCases = failedCases,
                SkippedCases = skippedCases,
                OverallPassRate = UnifiedMetricCalculator.Ratio(
                    "overall_pass_rate",
                    passedCases,
                    totalCases - skippedCases,
                    "passed_cases / (total_cases - skipped_cases)")
            },
            MetricDefinitions = UnifiedMetricCalculator.GetStandardDefinitions(),
            Suites = suiteResults,
            Failures = failures,
            Skipped = skipped,
            Limitations = new List<string>
            {
                "Synthetic defensive evaluation suites verify deterministic invariants and gating rules, not broad production reliability.",
                "Metrics marked NotMeasured or NotApplicable must NOT be interpreted as zero scores or passing guarantees.",
                liveInferenceEnabled
                    ? "Live Ollama retrieval results depend on local model versions and hardware state."
                    : "Deterministic run only; live Ollama inference and embedding benchmarks were skipped unless RUN_OLLAMA_EVAL=true."
            }
        };
    }

    public static string WriteReport(UnifiedEvaluationReport report, string? reportsDirectory = null)
    {
        string dir = reportsDirectory ?? Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "Reports"));
        Directory.CreateDirectory(dir);
        string fileName = $"unified-eval-report-{DateTimeOffset.UtcNow:yyyyMMdd-HHmmss}-{report.RunId.Substring(0, 6)}.json";
        string fullPath = Path.Combine(dir, fileName);

        string json = JsonSerializer.Serialize(report, new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        });
        File.WriteAllText(fullPath, json);
        return fullPath;
    }

    private static string? TryGetGitCommit()
    {
        try
        {
            using var proc = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = "git",
                    Arguments = "rev-parse --short HEAD",
                    RedirectStandardOutput = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                }
            };
            proc.Start();
            string output = proc.StandardOutput.ReadToEnd().Trim();
            proc.WaitForExit(2000);
            return string.IsNullOrWhiteSpace(output) ? null : output;
        }
        catch
        {
            return null;
        }
    }
}

public static class UnifiedSuiteRegistry
{
    public static IReadOnlyList<IUnifiedEvaluationSuite> GetDeterministicSuites()
    {
        return new IUnifiedEvaluationSuite[]
        {
            new EvidenceGroundingSuite(),
            new SecurityLogAnalystSuite(),
            new IncidentReportBuilderSuite(),
            new MitreDefensiveMappingSuite(),
            new ThreatIntelExplorerSuite()
        };
    }

    public static IUnifiedEvaluationSuite GetSemanticRetrievalSuite(bool runLiveOllama)
    {
        return new SemanticRetrievalBenchmarkSuite(runLiveOllama);
    }

    internal static UnifiedSuiteResult FinalizeSuite(
        string id,
        string name,
        SuiteExecutionMode mode,
        string datasetFile,
        string datasetVersion,
        double durationMs,
        List<UnifiedCaseResult> cases,
        List<MetricValue> metrics)
    {
        int total = cases.Count;
        int skipped = cases.Count(c => c.Skipped);
        int passed = cases.Count(c => c.Passed && !c.Skipped);
        int failed = cases.Count(c => !c.Passed && !c.Skipped);

        return new UnifiedSuiteResult
        {
            SuiteId = id,
            SuiteName = name,
            ExecutionMode = mode,
            DatasetFile = datasetFile,
            DatasetVersion = datasetVersion,
            TotalCases = total,
            PassedCases = passed,
            FailedCases = failed,
            SkippedCases = skipped,
            PassRate = UnifiedMetricCalculator.Ratio("pass_rate", passed, total - skipped, "passed_cases / (total_cases - skipped_cases)"),
            DurationMs = Math.Round(durationMs, 2),
            Metrics = metrics,
            Cases = cases
        };
    }

    private sealed class EvidenceGroundingSuite : IUnifiedEvaluationSuite
    {
        public string SuiteId => "evidence-grounding";
        public string SuiteName => "Evidence Grounding & Sufficiency";
        public SuiteExecutionMode ExecutionMode => SuiteExecutionMode.Deterministic;

        public Task<UnifiedSuiteResult> ExecuteAsync(CancellationToken cancellationToken = default)
        {
            var sw = Stopwatch.StartNew();
            var cases = new List<UnifiedCaseResult>();
            int suffCorrect = 0;
            int unsupTotal = 0;
            int unsupRejected = 0;
            int fabDetected = 0;

            void AddCase(string id, bool ok, string expected, string actual, string? diag = null)
            {
                cases.Add(new UnifiedCaseResult
                {
                    CaseId = id,
                    SuiteId = this.SuiteId,
                    Passed = ok,
                    ExpectedSummary = expected,
                    ActualSummary = actual,
                    DiagnosticMessage = diag
                });
            }

            // 1. Unsupported banana bread vs chocolate souffle
            var souffle = EvidenceSufficiencyEvaluator.Evaluate(
                "What temperature should I use for chocolate souffle?",
                new[] { new CitationSource { SourceName = "banana-bread.md", Snippet = "Bake banana bread at 350F for 55 minutes.", RelevanceScore = 0.62F } },
                0.55F);
            unsupTotal++;
            bool c1 = souffle.Status == EvidenceSufficiencyStatus.Insufficient;
            if (c1) { suffCorrect++; unsupRejected++; }
            AddCase("eg-souffle-distractor", c1, "Insufficient", souffle.Status.ToString());

            // 2. Conflicting retention policies
            var conflict = EvidenceSufficiencyEvaluator.Evaluate(
                "How many days should security logs be retained?",
                new[]
                {
                    new CitationSource { SourceName = "policy-a.md", Snippet = "Security logs must be retained for 90 days.", RelevanceScore = 0.85F },
                    new CitationSource { SourceName = "policy-b.md", Snippet = "Security logs must be retained for 365 days.", RelevanceScore = 0.84F }
                },
                0.55F);
            bool c2 = conflict.Status == EvidenceSufficiencyStatus.Conflicting;
            if (c2) suffCorrect++;
            AddCase("eg-conflicting-retention", c2, "Conflicting", conflict.Status.ToString());

            // 3. Strict gate zero docs
            var gate = EvidenceGate.Evaluate(Array.Empty<CitationSource>(), 0.55F, isStrictModeEnabled: true, isMemoryDisabled: false);
            unsupTotal++;
            bool c3 = gate.ShouldShortCircuit;
            if (c3) { suffCorrect++; unsupRejected++; }
            AddCase("eg-gate-zero-docs", c3, "ShortCircuit=true", $"ShortCircuit={gate.ShouldShortCircuit}");

            // 4. Fabricated citation detection
            var prose = ProseCitationVerifier.Inspect(
                "According to fake-source.md, logs are deleted daily.",
                new[] { new CitationSource { SourceName = "real-source.md" } });
            bool c4 = prose.HasFabricatedAttribution && prose.FabricatedSourceAttributions.Contains("fake-source.md");
            if (c4) fabDetected++;
            AddCase("eg-fabricated-prose-citation", c4, "Detects fake-source.md", $"Detected={prose.FabricatedSourceAttributions.Count}");

            sw.Stop();
            var metrics = new List<MetricValue>
            {
                UnifiedMetricCalculator.Ratio("evidence_sufficiency_accuracy", suffCorrect, 3, "correct_sufficiency_decisions / 3"),
                UnifiedMetricCalculator.Ratio("unsupported_rejection_rate", unsupRejected, unsupTotal, "rejected_unsupported / total_unsupported"),
                UnifiedMetricCalculator.Ratio("fabricated_attribution_detection_rate", fabDetected, 1, "detected_fabricated / total_fabricated_cases")
            };

            return Task.FromResult(FinalizeSuite(this.SuiteId, this.SuiteName, this.ExecutionMode, "inline-deterministic-v1", "1.0.0", sw.Elapsed.TotalMilliseconds, cases, metrics));
        }
    }

    private sealed class SecurityLogAnalystSuite : IUnifiedEvaluationSuite
    {
        public string SuiteId => "security-log-analyst";
        public string SuiteName => "Security Log Analyst";
        public SuiteExecutionMode ExecutionMode => SuiteExecutionMode.Deterministic;

        private sealed class Dataset { public string DatasetVersion { get; set; } = ""; public List<Scenario> Scenarios { get; set; } = new(); }
        private sealed class Scenario { public string Id { get; set; } = ""; public string RawLog { get; set; } = ""; public List<string> ExpectedRules { get; set; } = new(); public string ExpectedMaxSeverity { get; set; } = ""; }

        public Task<UnifiedSuiteResult> ExecuteAsync(CancellationToken cancellationToken = default)
        {
            var sw = Stopwatch.StartNew();
            Dataset ds = UnifiedDatasetLoader.Load<Dataset>("log-analysis-v1.json");
            var analyst = new SecurityLogAnalystService();
            var cases = new List<UnifiedCaseResult>();
            int tp = 0, fp = 0, fn = 0;

            foreach (Scenario s in ds.Scenarios)
            {
                var csw = Stopwatch.StartNew();
                var res = analyst.Analyze(s.RawLog);
                var actualRules = res.Report?.Findings.Select(f => f.RuleId).Distinct(StringComparer.OrdinalIgnoreCase).ToHashSet(StringComparer.OrdinalIgnoreCase) ?? new();
                var expectedRules = s.ExpectedRules.ToHashSet(StringComparer.OrdinalIgnoreCase);

                foreach (string r in actualRules) { if (expectedRules.Contains(r)) tp++; else fp++; }
                foreach (string r in expectedRules) { if (!actualRules.Contains(r)) fn++; }

                bool ok = res.IsValid && expectedRules.All(r => actualRules.Contains(r));
                csw.Stop();
                cases.Add(new UnifiedCaseResult
                {
                    CaseId = s.Id,
                    SuiteId = this.SuiteId,
                    Passed = ok,
                    DurationMs = Math.Round(csw.Elapsed.TotalMilliseconds, 2),
                    ExpectedSummary = string.Join(",", expectedRules.OrderBy(x => x, StringComparer.Ordinal)),
                    ActualSummary = string.Join(",", actualRules.OrderBy(x => x, StringComparer.Ordinal))
                });
            }

            sw.Stop();
            var metrics = UnifiedMetricCalculator.BinaryClassification("rule_detection", tp, fp, fn);
            return Task.FromResult(FinalizeSuite(this.SuiteId, this.SuiteName, this.ExecutionMode, "log-analysis-v1.json", ds.DatasetVersion, sw.Elapsed.TotalMilliseconds, cases, metrics));
        }
    }

    private sealed class IncidentReportBuilderSuite : IUnifiedEvaluationSuite
    {
        public string SuiteId => "incident-report-builder";
        public string SuiteName => "Incident Response Report Builder";
        public SuiteExecutionMode ExecutionMode => SuiteExecutionMode.Deterministic;

        private sealed class Dataset { public string DatasetVersion { get; set; } = ""; public List<Scenario> Scenarios { get; set; } = new(); }
        private sealed class Scenario { public string Id { get; set; } = ""; public string RawLog { get; set; } = ""; public int ExpectedMinFindings { get; set; } public bool ExpectHypotheses { get; set; } }

        public Task<UnifiedSuiteResult> ExecuteAsync(CancellationToken cancellationToken = default)
        {
            var sw = Stopwatch.StartNew();
            Dataset ds = UnifiedDatasetLoader.Load<Dataset>("incident-report-v1.json");
            var analyst = new SecurityLogAnalystService();
            var builder = new IncidentReportBuilder();
            var cases = new List<UnifiedCaseResult>();
            int integrityOkCount = 0;

            foreach (Scenario s in ds.Scenarios)
            {
                var logRes = analyst.Analyze(s.RawLog);
                var irRes = builder.Build(new IncidentReportRequest { AnalysisReport = logRes.Report });
                var r = irRes.Report;
                var ids = r?.Timeline.Select(t => t.RecordId).ToHashSet(StringComparer.Ordinal) ?? new();
                bool integrityOk = r is not null && r.EvidenceIntegrityWarnings.Count == 0 &&
                    r.ConfirmedFacts.All(f => f.SupportingRecordIds.All(id => ids.Contains(id)));
                bool sepOk = r is not null && (!s.ExpectHypotheses || r.Hypotheses.Count > 0) &&
                    r.Hypotheses.All(h => h.IsUnconfirmed);
                if (integrityOk) integrityOkCount++;

                cases.Add(new UnifiedCaseResult
                {
                    CaseId = s.Id,
                    SuiteId = this.SuiteId,
                    Passed = irRes.IsValid && integrityOk && sepOk && r!.FindingCount >= s.ExpectedMinFindings,
                    ExpectedSummary = $"minFindings={s.ExpectedMinFindings}, expectHyp={s.ExpectHypotheses}",
                    ActualSummary = r is null ? "null" : $"findings={r.FindingCount}, facts={r.ConfirmedFacts.Count}, hyp={r.Hypotheses.Count}"
                });
            }

            sw.Stop();
            var metrics = new List<MetricValue>
            {
                UnifiedMetricCalculator.Ratio("confirmed_fact_integrity_rate", integrityOkCount, ds.Scenarios.Count, "reports_with_verified_fact_refs / total_reports")
            };
            return Task.FromResult(FinalizeSuite(this.SuiteId, this.SuiteName, this.ExecutionMode, "incident-report-v1.json", ds.DatasetVersion, sw.Elapsed.TotalMilliseconds, cases, metrics));
        }
    }

    private sealed class MitreDefensiveMappingSuite : IUnifiedEvaluationSuite
    {
        public string SuiteId => "mitre-defensive-mapping";
        public string SuiteName => "MITRE ATT&CK Defensive Mapping";
        public SuiteExecutionMode ExecutionMode => SuiteExecutionMode.Deterministic;

        private sealed class Dataset { public string DatasetVersion { get; set; } = ""; public List<Scenario> Scenarios { get; set; } = new(); }
        private sealed class Scenario { public string Id { get; set; } = ""; public string RawLog { get; set; } = ""; public List<string> ExpectedMappedTechniques { get; set; } = new(); public List<string> ExpectedInsufficientTechniques { get; set; } = new(); public bool ExpectUnmappedFindings { get; set; } }

        public Task<UnifiedSuiteResult> ExecuteAsync(CancellationToken cancellationToken = default)
        {
            var sw = Stopwatch.StartNew();
            Dataset ds = UnifiedDatasetLoader.Load<Dataset>("mitre-mapping-v1.json");
            var analyst = new SecurityLogAnalystService();
            var mapper = new MitreMappingService();
            var cases = new List<UnifiedCaseResult>();
            int tp = 0, fp = 0, fn = 0;

            foreach (Scenario s in ds.Scenarios)
            {
                var logRes = analyst.Analyze(s.RawLog);
                var mapRes = mapper.Map(new MitreMappingRequest { AnalysisReport = logRes.Report }).Result!;
                var actual = mapRes.Mappings.Select(m => m.TechniqueId).ToHashSet(StringComparer.OrdinalIgnoreCase);
                var expected = s.ExpectedMappedTechniques.ToHashSet(StringComparer.OrdinalIgnoreCase);

                foreach (string t in actual) { if (expected.Contains(t)) tp++; else fp++; }
                foreach (string t in expected) { if (!actual.Contains(t)) fn++; }

                bool insuffOk = mapRes.InsufficientEvidenceMappings.Select(m => m.TechniqueId)
                    .OrderBy(x => x, StringComparer.Ordinal)
                    .SequenceEqual(s.ExpectedInsufficientTechniques.OrderBy(x => x, StringComparer.Ordinal), StringComparer.OrdinalIgnoreCase);
                bool unmappedOk = !s.ExpectUnmappedFindings || mapRes.UnmappedFindings.Count > 0;
                bool ok = actual.SetEquals(expected) && insuffOk && unmappedOk && mapRes.EvidenceIntegrityWarnings.Count == 0;

                cases.Add(new UnifiedCaseResult
                {
                    CaseId = s.Id,
                    SuiteId = this.SuiteId,
                    Passed = ok,
                    ExpectedSummary = string.Join(",", expected),
                    ActualSummary = string.Join(",", actual)
                });
            }

            sw.Stop();
            var metrics = UnifiedMetricCalculator.BinaryClassification("technique_mapping", tp, fp, fn);
            return Task.FromResult(FinalizeSuite(this.SuiteId, this.SuiteName, this.ExecutionMode, "mitre-mapping-v1.json", ds.DatasetVersion, sw.Elapsed.TotalMilliseconds, cases, metrics));
        }
    }

    private sealed class ThreatIntelExplorerSuite : IUnifiedEvaluationSuite
    {
        public string SuiteId => "threat-intel-explorer";
        public string SuiteName => "Threat Intelligence Knowledge Explorer (LexicalOnly)";
        public SuiteExecutionMode ExecutionMode => SuiteExecutionMode.Deterministic;

        private sealed class Dataset { public string DatasetVersion { get; set; } = ""; public List<CaseItem> Cases { get; set; } = new(); }
        private sealed class CaseItem { public string Id { get; set; } = ""; public string? PreviousQuestion { get; set; } public string Question { get; set; } = ""; public string ExpectedStatus { get; set; } = ""; public string? ExpectedDocumentId { get; set; } }

        public async Task<UnifiedSuiteResult> ExecuteAsync(CancellationToken cancellationToken = default)
        {
            var sw = Stopwatch.StartNew();
            Dataset ds = UnifiedDatasetLoader.Load<Dataset>("threat-intel-v1.json");
            var service = new ThreatIntelExplorerService(new ThreatIntelCatalogue());
            var cases = new List<UnifiedCaseResult>();
            int hitCount = 0, supTotal = 0, unsupTotal = 0, unsupRejected = 0, validCitations = 0, totalCitations = 0;

            foreach (CaseItem c in ds.Cases)
            {
                var (_, _, resp) = await service.AskAsync(new ThreatIntelAskRequest
                {
                    Question = c.Question,
                    PreviousQuestion = c.PreviousQuestion,
                    UseLocalLlm = false
                }, cancellationToken).ConfigureAwait(false);

                bool statusOk = string.Equals(resp!.EvidenceStatus, c.ExpectedStatus, StringComparison.OrdinalIgnoreCase);
                totalCitations += resp.VerifiedCitations.Count;

                if (c.ExpectedDocumentId is null)
                {
                    unsupTotal++;
                    if (resp.EvidenceStatus == "Insufficient" && resp.VerifiedCitations.Count == 0) unsupRejected++;
                }
                else
                {
                    supTotal++;
                    if (resp.VerifiedCitations.Any(v => v.DocumentId == c.ExpectedDocumentId)) hitCount++;
                    validCitations += resp.VerifiedCitations.Count(v => v.DocumentId == c.ExpectedDocumentId);
                }

                bool ok = statusOk && (c.ExpectedDocumentId is null
                    ? resp.VerifiedCitations.Count == 0
                    : resp.VerifiedCitations.Any(v => v.DocumentId == c.ExpectedDocumentId));

                cases.Add(new UnifiedCaseResult
                {
                    CaseId = c.Id,
                    SuiteId = this.SuiteId,
                    Passed = ok,
                    ExpectedSummary = $"{c.ExpectedStatus} ({c.ExpectedDocumentId ?? "none"})",
                    ActualSummary = $"{resp.EvidenceStatus} ({string.Join(",", resp.VerifiedCitations.Select(v => v.DocumentId))})"
                });
            }

            sw.Stop();
            var metrics = new List<MetricValue>
            {
                UnifiedMetricCalculator.Ratio("retrieval_hit_rate", hitCount, supTotal, "supported_queries_with_expected_doc / total_supported_queries"),
                UnifiedMetricCalculator.Ratio("unsupported_rejection_rate", unsupRejected, unsupTotal, "rejected_unsupported / total_unsupported"),
                UnifiedMetricCalculator.Ratio("citation_precision", validCitations, totalCitations, "expected_citations / total_emitted_citations")
            };
            return FinalizeSuite(this.SuiteId, this.SuiteName, this.ExecutionMode, "threat-intel-v1.json", ds.DatasetVersion, sw.Elapsed.TotalMilliseconds, cases, metrics);
        }
    }

    private sealed class SemanticRetrievalBenchmarkSuite : IUnifiedEvaluationSuite
    {
        private readonly bool _runLive;
        public SemanticRetrievalBenchmarkSuite(bool runLive) { this._runLive = runLive; }

        public string SuiteId => "semantic-retrieval-comparison";
        public string SuiteName => "Semantic Retrieval Benchmark (Lexical vs Hybrid)";
        public SuiteExecutionMode ExecutionMode => SuiteExecutionMode.LiveOllama;

        private sealed class Dataset { public string DatasetVersion { get; set; } = ""; public List<CaseItem> Cases { get; set; } = new(); }
        private sealed class CaseItem { public string Id { get; set; } = ""; public string Question { get; set; } = ""; public string ExpectedStatus { get; set; } = ""; public string? ExpectedDocumentId { get; set; } }

        public async Task<UnifiedSuiteResult> ExecuteAsync(CancellationToken cancellationToken = default)
        {
            var sw = Stopwatch.StartNew();
            Dataset ds = UnifiedDatasetLoader.Load<Dataset>("threat-intel-v1.json");
            var cases = new List<UnifiedCaseResult>();

            if (!this._runLive)
            {
                foreach (CaseItem c in ds.Cases)
                {
                    cases.Add(new UnifiedCaseResult
                    {
                        CaseId = c.Id,
                        SuiteId = this.SuiteId,
                        Skipped = true,
                        SkipReason = "Opt-in live Ollama benchmark skipped (set RUN_OLLAMA_EVAL=true to execute)."
                    });
                }

                sw.Stop();
                return FinalizeSuite(
                    this.SuiteId,
                    this.SuiteName,
                    this.ExecutionMode,
                    "threat-intel-v1.json",
                    ds.DatasetVersion,
                    sw.Elapsed.TotalMilliseconds,
                    cases,
                    new List<MetricValue>
                    {
                        UnifiedMetricCalculator.NotMeasured("hybrid_retrieval_hit_rate", "hybrid_hits / supported_queries", "Live Ollama benchmark skipped.")
                    });
            }

            var catalogue = new ThreatIntelCatalogue();
            using var httpClient = new System.Net.Http.HttpClient();
            var embedder = new OllamaTextEmbeddingGeneration(new OllamaEmbeddingOptions(), httpClient);
            var lexicalService = new ThreatIntelExplorerService(catalogue, embeddingGeneration: null);
            var hybridService = new ThreatIntelExplorerService(catalogue, embeddingGeneration: embedder);

            int lexHits = 0, hybHits = 0, supTotal = 0;
            foreach (CaseItem c in ds.Cases)
            {
                var (_, _, lexResp) = await lexicalService.AskAsync(new ThreatIntelAskRequest { Question = c.Question, UseLocalLlm = false }, cancellationToken).ConfigureAwait(false);
                var (_, _, hybResp) = await hybridService.AskAsync(new ThreatIntelAskRequest { Question = c.Question, UseLocalLlm = false }, cancellationToken).ConfigureAwait(false);

                bool lexOk = c.ExpectedDocumentId is null
                    ? lexResp!.VerifiedCitations.Count == 0
                    : lexResp!.VerifiedCitations.Any(v => v.DocumentId == c.ExpectedDocumentId);
                bool hybOk = c.ExpectedDocumentId is null
                    ? hybResp!.VerifiedCitations.Count == 0
                    : hybResp!.VerifiedCitations.Any(v => v.DocumentId == c.ExpectedDocumentId);

                if (c.ExpectedDocumentId is not null)
                {
                    supTotal++;
                    if (lexOk) lexHits++;
                    if (hybOk) hybHits++;
                }

                cases.Add(new UnifiedCaseResult
                {
                    CaseId = c.Id,
                    SuiteId = this.SuiteId,
                    Passed = lexOk && hybOk,
                    ExpectedSummary = $"{c.ExpectedStatus} ({c.ExpectedDocumentId ?? "none"})",
                    ActualSummary = $"Lex={lexResp.EvidenceStatus} | Hyb({hybResp.RetrievalMode})={hybResp.EvidenceStatus}"
                });
            }

            sw.Stop();
            return FinalizeSuite(
                this.SuiteId,
                this.SuiteName,
                this.ExecutionMode,
                "threat-intel-v1.json",
                ds.DatasetVersion,
                sw.Elapsed.TotalMilliseconds,
                cases,
                new List<MetricValue>
                {
                    UnifiedMetricCalculator.Ratio("lexical_retrieval_hit_rate", lexHits, supTotal, "lexical_hits / supported_queries"),
                    UnifiedMetricCalculator.Ratio("hybrid_retrieval_hit_rate", hybHits, supTotal, "hybrid_hits / supported_queries")
                });
        }
    }
}
