// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System;
using System.Linq;
using System.Threading.Tasks;
using Xunit;
using Xunit.Abstractions;

namespace CopilotChat.Tests.Evaluation.Unified;

public sealed class UnifiedEvaluationTests
{
    private readonly ITestOutputHelper _output;

    public UnifiedEvaluationTests(ITestOutputHelper output)
    {
        this._output = output;
    }

    [Fact]
    [Trait("Category", "Unit")]
    [Trait("Category", "UnifiedEval")]
    public void MetricCalculator_DistinguishesNotApplicableNotMeasuredAndBinaryScores()
    {
        var na = UnifiedMetricCalculator.Ratio("empty_ratio", 0, 0, "num/den");
        Assert.Equal(MetricState.NotApplicable, na.State);
        Assert.Null(na.Value);

        var nm = UnifiedMetricCalculator.NotMeasured("skipped_metric", "num/den", "Ollama skipped");
        Assert.Equal(MetricState.NotMeasured, nm.State);
        Assert.Null(nm.Value);

        var cls = UnifiedMetricCalculator.BinaryClassification("demo", truePositives: 3, falsePositives: 1, falseNegatives: 0);
        Assert.Equal(0.75, cls.Single(m => m.Name == "demo_precision").Value);
        Assert.Equal(1.0, cls.Single(m => m.Name == "demo_recall").Value);
        Assert.InRange(cls.Single(m => m.Name == "demo_f1").Value!.Value, 0.857, 0.858);
    }

    [Fact]
    [Trait("Category", "Unit")]
    [Trait("Category", "UnifiedEval")]
    public async Task RunAllDeterministicSuites_WritesUnifiedJsonReport()
    {
        var suites = UnifiedSuiteRegistry.GetDeterministicSuites()
            .Append(UnifiedSuiteRegistry.GetSemanticRetrievalSuite(runLiveOllama: false));

        var runner = new UnifiedEvaluationRunner(suites);
        UnifiedEvaluationReport report = await runner.RunAsync(liveInferenceEnabled: false);

        string reportPath = UnifiedEvaluationRunner.WriteReport(report);
        this._output.WriteLine($"Unified deterministic evaluation report written to: {reportPath}");
        this._output.WriteLine($"Total: {report.Summary.TotalCases} | Passed: {report.Summary.PassedCases} | Failed: {report.Summary.FailedCases} | Skipped: {report.Summary.SkippedCases}");

        Assert.Equal(0, report.Summary.FailedCases);
        Assert.True(report.Summary.PassedCases > 0);
        Assert.True(report.Summary.SkippedCases > 0); // live Ollama suite explicitly skipped
    }

    [Fact]
    [Trait("Category", "Evaluation")]
    [Trait("Category", "UnifiedEval")]
    public async Task RunSemanticRetrievalBenchmark_WithLocalOllama_WritesUnifiedJsonReport()
    {
        bool runLive = string.Equals(Environment.GetEnvironmentVariable("RUN_OLLAMA_EVAL"), "true", StringComparison.OrdinalIgnoreCase);
        if (!runLive)
        {
            this._output.WriteLine("Skipping live Ollama semantic retrieval benchmark (set RUN_OLLAMA_EVAL=true to run).");
            return;
        }

        var runner = new UnifiedEvaluationRunner(new[] { UnifiedSuiteRegistry.GetSemanticRetrievalSuite(runLiveOllama: true) });
        UnifiedEvaluationReport report = await runner.RunAsync(liveInferenceEnabled: true);

        string reportPath = UnifiedEvaluationRunner.WriteReport(report);
        this._output.WriteLine($"Unified live semantic retrieval benchmark written to: {reportPath}");
        Assert.Equal(0, report.Summary.FailedCases);
    }
}
