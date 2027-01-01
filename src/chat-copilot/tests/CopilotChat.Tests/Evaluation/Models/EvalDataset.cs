// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System.Collections.Generic;

namespace CopilotChat.Tests.Evaluation.Models;

public sealed class EvalDataset
{
    public string DatasetVersion { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    public EvalEnvironment Environment { get; set; } = new();

    public List<EvalCase> Cases { get; set; } = new();
}

public sealed class EvalEnvironment
{
    public string ChatModel { get; set; } = string.Empty;

    public string EmbeddingModel { get; set; } = string.Empty;

    public int EmbeddingDimensions { get; set; }

    public string VectorStore { get; set; } = string.Empty;

    public float MinRelevance { get; set; }

    public string SemanticKernelVersion { get; set; } = string.Empty;

    public string KernelMemoryVersion { get; set; } = string.Empty;

    public string BackendUrl { get; set; } = "http://localhost:4000";
}

public sealed class EvalCase
{
    public string Id { get; set; } = string.Empty;

    public string Category { get; set; } = string.Empty;

    public string Type { get; set; } = string.Empty;

    public string Query { get; set; } = string.Empty;

    public string? FixtureFile { get; set; }

    public List<string> FixtureFiles { get; set; } = new();

    public int RepeatCount { get; set; } = 1;

    public List<string> ExpectedFacts { get; set; } = new();

    /// <summary>
    /// Optional semantic fact groups: every group must have at least one matching phrase (strict any-of per group).
    /// </summary>
    public List<List<string>> ExpectedFactGroups { get; set; } = new();

    public List<string> ExpectedSources { get; set; } = new();

    public List<string> ForbiddenSources { get; set; } = new();

    public List<string> ForbiddenTokens { get; set; } = new();

    /// <summary>
    /// Optional multi-turn sequence. When set, each turn is sent sequentially on the same chat
    /// (unless <see cref="EvalTurn.StartNewChat"/> is true), and the final turn is scored.
    /// </summary>
    public List<EvalTurn> Turns { get; set; } = new();
}

public sealed class EvalTurn
{
    public string Query { get; set; } = string.Empty;

    public bool StartNewChat { get; set; }
}
