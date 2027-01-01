// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace CopilotChat.Tests.Evaluation.Unified;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum MetricState
{
    Measured,
    NotMeasured,
    NotApplicable
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum SuiteExecutionMode
{
    Deterministic,
    LiveOllama
}

public sealed class MetricDefinition
{
    public string Name { get; set; } = string.Empty;

    public string Formula { get; set; } = string.Empty;

    public string Denominator { get; set; } = string.Empty;
}

public sealed class MetricValue
{
    public string Name { get; set; } = string.Empty;

    public MetricState State { get; set; } = MetricState.NotMeasured;

    public double? Value { get; set; }

    public int? Numerator { get; set; }

    public int? Denominator { get; set; }

    public string Formula { get; set; } = string.Empty;

    public string? Notes { get; set; }
}

public sealed class UnifiedCaseResult
{
    public string CaseId { get; set; } = string.Empty;

    public string SuiteId { get; set; } = string.Empty;

    public bool Passed { get; set; }

    public bool Skipped { get; set; }

    public string? SkipReason { get; set; }

    public double DurationMs { get; set; }

    public string ExpectedSummary { get; set; } = string.Empty;

    public string ActualSummary { get; set; } = string.Empty;

    public string? DiagnosticMessage { get; set; }

    public Dictionary<string, bool> Checks { get; set; } = new();
}

public sealed class UnifiedSuiteResult
{
    public string SuiteId { get; set; } = string.Empty;

    public string SuiteName { get; set; } = string.Empty;

    public SuiteExecutionMode ExecutionMode { get; set; } = SuiteExecutionMode.Deterministic;

    public string DatasetFile { get; set; } = string.Empty;

    public string DatasetVersion { get; set; } = string.Empty;

    public int TotalCases { get; set; }

    public int PassedCases { get; set; }

    public int FailedCases { get; set; }

    public int SkippedCases { get; set; }

    public MetricValue PassRate { get; set; } = new();

    public double DurationMs { get; set; }

    public List<MetricValue> Metrics { get; set; } = new();

    public List<UnifiedCaseResult> Cases { get; set; } = new();
}

public sealed class UnifiedReportSummary
{
    public int TotalSuites { get; set; }

    public int TotalCases { get; set; }

    public int PassedCases { get; set; }

    public int FailedCases { get; set; }

    public int SkippedCases { get; set; }

    public MetricValue OverallPassRate { get; set; } = new();
}

public sealed class ModelConfigurationSnapshot
{
    public string ChatModel { get; set; } = "qwen2.5:3b";

    public string EmbeddingModel { get; set; } = "nomic-embed-text";

    public int EmbeddingDimensions { get; set; } = 768;

    public string OllamaEndpoint { get; set; } = "http://localhost:11434";

    public bool LiveInferenceEnabled { get; set; }
}

public sealed class RuntimeEnvironmentSnapshot
{
    public string OsDescription { get; set; } = string.Empty;

    public string FrameworkDescription { get; set; } = string.Empty;

    public string ProcessArchitecture { get; set; } = string.Empty;
}

public sealed class UnifiedEvaluationReport
{
    public string SchemaVersion { get; set; } = "1.0.0";

    public string RunId { get; set; } = string.Empty;

    public DateTimeOffset StartedAtUtc { get; set; }

    public DateTimeOffset EndedAtUtc { get; set; }

    public double TotalDurationMs { get; set; }

    public string? GitCommit { get; set; }

    public RuntimeEnvironmentSnapshot RuntimeEnvironment { get; set; } = new();

    public ModelConfigurationSnapshot ModelConfiguration { get; set; } = new();

    public Dictionary<string, string> CatalogueVersions { get; set; } = new();

    public Dictionary<string, string> DatasetVersions { get; set; } = new();

    public UnifiedReportSummary Summary { get; set; } = new();

    public List<MetricDefinition> MetricDefinitions { get; set; } = new();

    public List<UnifiedSuiteResult> Suites { get; set; } = new();

    public List<UnifiedCaseResult> Failures { get; set; } = new();

    public List<UnifiedCaseResult> Skipped { get; set; } = new();

    public List<string> Limitations { get; set; } = new();
}
