// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using CopilotChat.Tests.Evaluation.Unified;
using CopilotChat.WebApi.Services.EvaluationReports;
using Xunit;

namespace CopilotChat.Tests;

[Trait("Category", "Unit")]
public sealed class EvaluationReportReaderServiceTests : IDisposable
{
    private readonly string _tempDir;

    public EvaluationReportReaderServiceTests()
    {
        this._tempDir = Path.Combine(Path.GetTempPath(), $"cyberllm-eval-reader-{Guid.NewGuid():N}");
        Directory.CreateDirectory(this._tempDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(this._tempDir))
        {
            Directory.Delete(this._tempDir, recursive: true);
        }
    }

    private void WriteValidReport(string id, string startedAtUtc, int passed, int total, int skipped)
    {
        var payload = new
        {
            schemaVersion = "1.0.0",
            runId = "abc123",
            startedAtUtc,
            endedAtUtc = startedAtUtc,
            totalDurationMs = 120.5,
            summary = new
            {
                totalSuites = 1,
                totalCases = total,
                passedCases = passed,
                failedCases = total - passed - skipped,
                skippedCases = skipped,
                overallPassRate = new
                {
                    name = "overall_pass_rate",
                    state = total - skipped > 0 ? "Measured" : "NotApplicable",
                    value = total - skipped > 0 ? (double?)((double)passed / (total - skipped)) : null
                }
            },
            suites = Array.Empty<object>(),
            datasetVersions = new Dictionary<string, string> { ["threat-intel-v1.json"] = "1.0.0" },
            catalogueVersions = new Dictionary<string, string> { ["threat_intel"] = "TI-KB-2026.12-1.0.0" }
        };
        File.WriteAllText(Path.Combine(this._tempDir, $"{id}.json"), JsonSerializer.Serialize(payload));
    }

    [Fact]
    public void ListAndGetReports_SortsNewestFirstAndSupportsPagination()
    {
        this.WriteValidReport("unified-eval-report-20261226-080000-aaaaaa", "2026-12-26T08:00:00Z", 5, 5, 0);
        this.WriteValidReport("unified-eval-report-20261226-090000-bbbbbb", "2026-12-26T09:00:00Z", 4, 5, 0);
        this.WriteValidReport("unified-eval-report-20261226-100000-cccccc", "2026-12-26T10:00:00Z", 0, 2, 2);

        var service = new EvaluationReportReaderService(this._tempDir);
        var page1 = service.ListReports(page: 1, pageSize: 2);
        Assert.Equal(3, page1.TotalCount);
        Assert.Equal(2, page1.Reports.Count);
        Assert.Equal("unified-eval-report-20261226-100000-cccccc", page1.Reports[0].ReportId);
        // Metric state preserved: all-skipped run stays NotApplicable with null value
        Assert.Equal("NotApplicable", page1.Reports[0].OverallPassRateState);
        Assert.Null(page1.Reports[0].OverallPassRate);

        var page2 = service.ListReports(page: 2, pageSize: 2);
        Assert.Single(page2.Reports);
        Assert.Equal("unified-eval-report-20261226-080000-aaaaaa", page2.Reports[0].ReportId);

        var fetched = service.GetReport("unified-eval-report-20261226-090000-bbbbbb");
        Assert.Equal(EvaluationReadStatus.Ok, fetched.Status);
        Assert.NotNull(fetched.Report);
    }

    [Theory]
    [InlineData("../secrets")]
    [InlineData("..\\appsettings.json")]
    [InlineData("eval-report-20261226-064758")]
    [InlineData("unified-eval-report-20261226-080000-aaaaaa.json")]
    [InlineData("")]
    public void GetReport_RejectsInvalidAndPathTraversalIds(string invalidId)
    {
        var service = new EvaluationReportReaderService(this._tempDir);
        var res = service.GetReport(invalidId);
        Assert.Equal(EvaluationReadStatus.InvalidId, res.Status);
        Assert.Null(res.Report);
    }

    [Fact]
    public void GetReport_HandlesMissingAndCorruptedJsonExplicitly()
    {
        File.WriteAllText(Path.Combine(this._tempDir, "unified-eval-report-20261226-070000-dddddd.json"), "{ invalid json");

        var service = new EvaluationReportReaderService(this._tempDir);
        Assert.Equal(EvaluationReadStatus.NotFound, service.GetReport("unified-eval-report-20261226-060000-eeeeee").Status);
        Assert.Equal(EvaluationReadStatus.Corrupted, service.GetReport("unified-eval-report-20261226-070000-dddddd").Status);

        var list = service.ListReports();
        Assert.Equal(1, list.CorruptedFileCount);
        Assert.NotEmpty(list.Warnings);
    }

    [Fact]
    public void MetricCalculator_CalculatesMrrAndNdcgCorrectly()
    {
        var queries = new List<(IReadOnlyList<string>, IReadOnlyDictionary<string, int>)>
        {
            (new[] { "TI-DOC-001", "TI-DOC-002" }, new Dictionary<string, int> { ["TI-DOC-001"] = 2, ["TI-DOC-002"] = 1 }),
            (new[] { "TI-DOC-999", "TI-DOC-006" }, new Dictionary<string, int> { ["TI-DOC-006"] = 2 })
        };

        var mrr = UnifiedMetricCalculator.CalculateMrr("mrr", queries);
        Assert.Equal(MetricState.Measured, mrr.State);
        Assert.Equal(0.75, mrr.Value); // mean(1.0, 0.5)

        var ndcg = UnifiedMetricCalculator.CalculateNdcgAtK("ndcg_at_2", queries, 2);
        Assert.Equal(MetricState.Measured, ndcg.State);
        Assert.InRange(ndcg.Value!.Value, 0.80, 0.82); // mean(1.0, ~0.6309)
    }
}
