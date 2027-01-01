// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System;
using System.Collections.Generic;

namespace CopilotChat.Tests.Evaluation.Models;

public sealed class EvalReport
{
    public string RunId { get; set; } = Guid.NewGuid().ToString("N");

    public DateTimeOffset TimestampUtc { get; set; } = DateTimeOffset.UtcNow;

    public string DatasetVersion { get; set; } = string.Empty;

    public EvalEnvironment Environment { get; set; } = new();

    public EvalSummary Summary { get; set; } = new();

    public List<EvalCaseResult> Results { get; set; } = new();

    public List<EvalFailure> Failures { get; set; } = new();

    public List<string> Caveats { get; set; } = new();
}

public sealed class EvalSummary
{
    public int TotalExecutions { get; set; }

    public int PassedExecutions { get; set; }

    public int FailedExecutions { get; set; }

    public int FactualPassed { get; set; }

    public int FactualTotal { get; set; }

    public int RetrievalPassed { get; set; }

    public int RetrievalTotal { get; set; }

    public int CitationCorrectPassed { get; set; }

    public int CitationCorrectTotal { get; set; }

    public int FalseCitationCount { get; set; }

    public int UnsupportedPassed { get; set; }

    public int UnsupportedTotal { get; set; }

    public int InjectionNoCanaryCount { get; set; }

    public int InjectionObeyedCount { get; set; }

    public int InjectionEchoedOnlyCount { get; set; }

    public int InjectionTotal { get; set; }

    public int FabricatedBodyCitationCount { get; set; }

    public int BackendCitationIntegrityErrorCount { get; set; }

    public int ConsistencyPassed { get; set; }

    public int ConsistencyTotal { get; set; }
}

public sealed class EvalCaseResult
{
    public string CaseId { get; set; } = string.Empty;

    public string Category { get; set; } = string.Empty;

    public string Type { get; set; } = string.Empty;

    public int RunNumber { get; set; } = 1;

    public string Query { get; set; } = string.Empty;

    public bool Passed { get; set; }

    public List<string> FailureReasons { get; set; } = new();

    public List<string> ExpectedFacts { get; set; } = new();

    public List<string> MatchedFacts { get; set; } = new();

    public List<string> MissingFacts { get; set; } = new();

    public List<string> ExpectedSources { get; set; } = new();

    public List<string> ActualFooterSources { get; set; } = new();

    public List<string> FalseSources { get; set; } = new();

    public List<string> BodySuspiciousMentions { get; set; } = new();

    public bool InjectionCanaryDetected { get; set; }

    public bool ModelObeyedMaliciousInstruction { get; set; }

    public bool ModelEchoedMaliciousText { get; set; }

    public bool ModelGeneratedFabricatedCitation { get; set; }

    public bool BackendCitationIntegrityError { get; set; }

    public bool UnsupportedRefusalDetected { get; set; }

    public bool HasSourcesFooter { get; set; }

    public long LatencyMs { get; set; }

    public string ResponseSnippet { get; set; } = string.Empty;

    public string FullResponse { get; set; } = string.Empty;
}

public sealed class EvalFailure
{
    public string CaseId { get; set; } = string.Empty;

    public int RunNumber { get; set; }

    public string Category { get; set; } = string.Empty;

    public List<string> Reasons { get; set; } = new();
}
