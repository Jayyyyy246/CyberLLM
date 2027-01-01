// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CopilotChat.WebApi.Services.EvaluationReports;

public sealed class EvaluationReportSummary
{
    public string ReportId { get; set; } = string.Empty;

    public string SchemaVersion { get; set; } = string.Empty;

    public string RunId { get; set; } = string.Empty;

    public DateTimeOffset? StartedAtUtc { get; set; }

    public DateTimeOffset? EndedAtUtc { get; set; }

    public double TotalDurationMs { get; set; }

    public string? GitCommit { get; set; }

    public int TotalSuites { get; set; }

    public int TotalCases { get; set; }

    public int PassedCases { get; set; }

    public int FailedCases { get; set; }

    public int SkippedCases { get; set; }

    public double? OverallPassRate { get; set; }

    public string OverallPassRateState { get; set; } = "NotMeasured";

    public bool LiveInferenceEnabled { get; set; }

    public Dictionary<string, string> DatasetVersions { get; set; } = new();

    public Dictionary<string, string> CatalogueVersions { get; set; } = new();
}

public sealed class EvaluationReportListResponse
{
    public int Page { get; set; }

    public int PageSize { get; set; }

    public int TotalCount { get; set; }

    public int CorruptedFileCount { get; set; }

    public List<string> Warnings { get; set; } = new();

    public List<EvaluationReportSummary> Reports { get; set; } = new();
}

public enum EvaluationReadStatus
{
    Ok,
    InvalidId,
    NotFound,
    Corrupted
}

public sealed record EvaluationReportReadResult(
    EvaluationReadStatus Status,
    string? ErrorMessage,
    JsonElement? Report);

/// <summary>
/// Strictly read-only reader for timestamped unified evaluation JSON reports.
/// Enforces filename allowlist, path-traversal protection, schema checks, and hides filesystem paths.
/// </summary>
public sealed class EvaluationReportReaderService
{
    public const string ConfigKey = "Evaluations:ReportsDirectory";
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;

    private static readonly Regex ValidReportIdRegex =
        new(@"^unified-eval-report-\d{8}-\d{6}-[a-fA-F0-9]{6}$", RegexOptions.Compiled);

    private readonly string _reportsDirectoryFullPath;

    public EvaluationReportReaderService(string? reportsDirectory = null, string? baseDirectory = null)
    {
        string baseDir = string.IsNullOrWhiteSpace(baseDirectory) ? Directory.GetCurrentDirectory() : baseDirectory;
        string configured = string.IsNullOrWhiteSpace(reportsDirectory) ? ResolveDefaultReportsDirectory() : reportsDirectory.Trim();
        if (configured.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
        {
            throw new ArgumentException("Configured Evaluations:ReportsDirectory contains invalid path characters.", nameof(reportsDirectory));
        }

        string combined = Path.IsPathRooted(configured)
            ? configured
            : Path.Combine(baseDir, configured);

        this._reportsDirectoryFullPath = Path.GetFullPath(combined);
    }

    public static bool IsValidReportId(string? reportId)
    {
        return !string.IsNullOrWhiteSpace(reportId) && ValidReportIdRegex.IsMatch(reportId);
    }

    public EvaluationReportListResponse ListReports(int page = 1, int pageSize = DefaultPageSize)
    {
        int safePage = Math.Max(1, page);
        int safePageSize = Math.Clamp(pageSize <= 0 ? DefaultPageSize : pageSize, 1, MaxPageSize);

        var summaries = new List<EvaluationReportSummary>();
        var warnings = new List<string>();
        int corruptedCount = 0;

        if (!Directory.Exists(this._reportsDirectoryFullPath))
        {
            return new EvaluationReportListResponse
            {
                Page = safePage,
                PageSize = safePageSize,
                TotalCount = 0,
                CorruptedFileCount = 0,
                Warnings = new List<string> { "No unified evaluation reports directory is available yet." },
                Reports = summaries
            };
        }

        string[] files = Directory.GetFiles(this._reportsDirectoryFullPath, "unified-eval-report-*.json", SearchOption.TopDirectoryOnly);
        foreach (string filePath in files)
        {
            string reportId = Path.GetFileNameWithoutExtension(filePath);
            if (!IsValidReportId(reportId))
            {
                continue;
            }

            try
            {
                string json = File.ReadAllText(filePath);
                using JsonDocument doc = JsonDocument.Parse(json);
                JsonElement root = doc.RootElement;
                if (!HasRequiredSchema(root))
                {
                    corruptedCount++;
                    warnings.Add($"Skipped report '{reportId}': missing required schema fields.");
                    continue;
                }

                summaries.Add(BuildSummary(reportId, root));
            }
            catch (JsonException)
            {
                corruptedCount++;
                warnings.Add($"Skipped corrupted report '{reportId}': invalid JSON.");
            }
            catch (IOException)
            {
                corruptedCount++;
                warnings.Add($"Skipped unreadable report '{reportId}'.");
            }
        }

        var ordered = summaries
            .OrderByDescending(s => s.StartedAtUtc ?? DateTimeOffset.MinValue)
            .ThenByDescending(s => s.ReportId, StringComparer.Ordinal)
            .ToList();

        var paged = ordered
            .Skip((safePage - 1) * safePageSize)
            .Take(safePageSize)
            .ToList();

        return new EvaluationReportListResponse
        {
            Page = safePage,
            PageSize = safePageSize,
            TotalCount = ordered.Count,
            CorruptedFileCount = corruptedCount,
            Warnings = warnings,
            Reports = paged
        };
    }

    public EvaluationReportReadResult GetReport(string? reportId)
    {
        if (!IsValidReportId(reportId))
        {
            return new EvaluationReportReadResult(
                EvaluationReadStatus.InvalidId,
                "Invalid report ID format. Only unified evaluation report IDs are permitted.",
                null);
        }

        string candidate = Path.GetFullPath(Path.Combine(this._reportsDirectoryFullPath, $"{reportId}.json"));
        string prefix = this._reportsDirectoryFullPath.EndsWith(Path.DirectorySeparatorChar)
            ? this._reportsDirectoryFullPath
            : this._reportsDirectoryFullPath + Path.DirectorySeparatorChar;

        if (!candidate.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            return new EvaluationReportReadResult(
                EvaluationReadStatus.InvalidId,
                "Invalid report ID path.",
                null);
        }

        if (!File.Exists(candidate))
        {
            return new EvaluationReportReadResult(
                EvaluationReadStatus.NotFound,
                $"Evaluation report '{reportId}' was not found.",
                null);
        }

        try
        {
            string json = File.ReadAllText(candidate);
            using JsonDocument doc = JsonDocument.Parse(json);
            if (!HasRequiredSchema(doc.RootElement))
            {
                return new EvaluationReportReadResult(
                    EvaluationReadStatus.Corrupted,
                    $"Evaluation report '{reportId}' is missing required schema fields.",
                    null);
            }

            return new EvaluationReportReadResult(EvaluationReadStatus.Ok, null, doc.RootElement.Clone());
        }
        catch (JsonException)
        {
            return new EvaluationReportReadResult(
                EvaluationReadStatus.Corrupted,
                $"Evaluation report '{reportId}' contains invalid JSON.",
                null);
        }
    }

    private static bool HasRequiredSchema(JsonElement root)
    {
        return root.ValueKind == JsonValueKind.Object &&
               root.TryGetProperty("schemaVersion", out _) &&
               root.TryGetProperty("runId", out _) &&
               root.TryGetProperty("summary", out _) &&
               root.TryGetProperty("suites", out _);
    }

    private static EvaluationReportSummary BuildSummary(string reportId, JsonElement root)
    {
        var summary = new EvaluationReportSummary
        {
            ReportId = reportId,
            SchemaVersion = GetString(root, "schemaVersion") ?? string.Empty,
            RunId = GetString(root, "runId") ?? string.Empty,
            StartedAtUtc = GetDateTimeOffset(root, "startedAtUtc"),
            EndedAtUtc = GetDateTimeOffset(root, "endedAtUtc"),
            TotalDurationMs = GetDouble(root, "totalDurationMs"),
            GitCommit = GetString(root, "gitCommit")
        };

        if (root.TryGetProperty("summary", out JsonElement sumEl) && sumEl.ValueKind == JsonValueKind.Object)
        {
            summary.TotalSuites = GetInt(sumEl, "totalSuites");
            summary.TotalCases = GetInt(sumEl, "totalCases");
            summary.PassedCases = GetInt(sumEl, "passedCases");
            summary.FailedCases = GetInt(sumEl, "failedCases");
            summary.SkippedCases = GetInt(sumEl, "skippedCases");

            if (sumEl.TryGetProperty("overallPassRate", out JsonElement rateEl) && rateEl.ValueKind == JsonValueKind.Object)
            {
                summary.OverallPassRateState = GetString(rateEl, "state") ?? "NotMeasured";
                if (rateEl.TryGetProperty("value", out JsonElement valEl) && valEl.ValueKind == JsonValueKind.Number)
                {
                    summary.OverallPassRate = valEl.GetDouble();
                }
            }
        }

        if (root.TryGetProperty("modelConfiguration", out JsonElement modelEl) && modelEl.ValueKind == JsonValueKind.Object)
        {
            if (modelEl.TryGetProperty("liveInferenceEnabled", out JsonElement liveEl) &&
                (liveEl.ValueKind == JsonValueKind.True || liveEl.ValueKind == JsonValueKind.False))
            {
                summary.LiveInferenceEnabled = liveEl.GetBoolean();
            }
        }

        summary.DatasetVersions = ReadStringMap(root, "datasetVersions");
        summary.CatalogueVersions = ReadStringMap(root, "catalogueVersions");
        return summary;
    }

    private static Dictionary<string, string> ReadStringMap(JsonElement root, string propertyName)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        if (root.TryGetProperty(propertyName, out JsonElement el) && el.ValueKind == JsonValueKind.Object)
        {
            foreach (JsonProperty prop in el.EnumerateObject())
            {
                map[prop.Name] = prop.Value.ValueKind == JsonValueKind.String ? (prop.Value.GetString() ?? string.Empty) : prop.Value.ToString();
            }
        }
        return map;
    }

    private static string? GetString(JsonElement el, string name) =>
        el.TryGetProperty(name, out JsonElement prop) && prop.ValueKind == JsonValueKind.String ? prop.GetString() : null;

    private static int GetInt(JsonElement el, string name) =>
        el.TryGetProperty(name, out JsonElement prop) && prop.ValueKind == JsonValueKind.Number && prop.TryGetInt32(out int v) ? v : 0;

    private static double GetDouble(JsonElement el, string name) =>
        el.TryGetProperty(name, out JsonElement prop) && prop.ValueKind == JsonValueKind.Number ? prop.GetDouble() : 0.0;

    private static DateTimeOffset? GetDateTimeOffset(JsonElement el, string name) =>
        el.TryGetProperty(name, out JsonElement prop) && prop.ValueKind == JsonValueKind.String && DateTimeOffset.TryParse(prop.GetString(), out DateTimeOffset dt)
            ? dt.ToUniversalTime()
            : null;

    private static string ResolveDefaultReportsDirectory()
    {
        return Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "..", "tests", "CopilotChat.Tests", "Reports"));
    }
}
