// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;
using CopilotChat.WebApi.Services.LogAnalysis;

namespace CopilotChat.WebApi.Services.MitreMapping;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum MitreMappingConfidence
{
    High,
    Moderate,
    Low,
    InsufficientEvidence
}

/// <summary>
/// Curated, versioned defensive entry from the official MITRE ATT&amp;CK Enterprise matrix.
/// </summary>
public sealed class MitreTechniqueDefinition
{
    public string TechniqueId { get; set; } = string.Empty;

    public string TechniqueName { get; set; } = string.Empty;

    public string Tactic { get; set; } = string.Empty;

    public string DefensiveDescription { get; set; } = string.Empty;

    public string DetectionContext { get; set; } = string.Empty;

    public List<string> DefensiveMitigationReferences { get; set; } = new();

    public string ReferenceUrl { get; set; } = string.Empty;

    public string CatalogueVersion { get; set; } = string.Empty;

    public string SourceAttribution { get; set; } = string.Empty;
}

/// <summary>
/// Request payload for <c>POST /mitre/map</c>.
/// Consumes an existing <see cref="LogAnalysisReport"/> instead of raw logs.
/// </summary>
public sealed class MitreMappingRequest
{
    public LogAnalysisReport? AnalysisReport { get; set; }
}

/// <summary>
/// Evidence-grounded defensive association between existing findings and a MITRE ATT&amp;CK technique.
/// Associations never prove that an adversary actually executed the technique.
/// </summary>
public sealed class MitreTechniqueMapping
{
    public string MappingId { get; set; } = string.Empty;

    public string TechniqueId { get; set; } = string.Empty;

    public string TechniqueName { get; set; } = string.Empty;

    public string Tactic { get; set; } = string.Empty;

    public List<string> RelatedFindingIds { get; set; } = new();

    public List<string> SupportingRecordIds { get; set; } = new();

    public List<string> MissingRecordReferences { get; set; } = new();

    public string MappingRationale { get; set; } = string.Empty;

    public MitreMappingConfidence Confidence { get; set; } = MitreMappingConfidence.InsufficientEvidence;

    public string EvidenceSufficiency { get; set; } = string.Empty;

    public List<string> DefensiveMitigationReferences { get; set; } = new();

    public List<string> Limitations { get; set; } = new();

    public string ReferenceUrl { get; set; } = string.Empty;
}

/// <summary>
/// Finding that did not map to a technique in the curated catalogue.
/// </summary>
public sealed class UnmappedFinding
{
    public string FindingId { get; set; } = string.Empty;

    public string RuleId { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;

    public string Reason { get; set; } = string.Empty;
}

/// <summary>
/// Response returned by <see cref="MitreMappingService.Map"/>.
/// </summary>
public sealed class MitreMappingResult
{
    public string CatalogueVersion { get; set; } = string.Empty;

    public string SourceAttribution { get; set; } = string.Empty;

    public DateTimeOffset MappedAtUtc { get; set; }

    public int TotalFindingsEvaluated { get; set; }

    public List<MitreTechniqueMapping> Mappings { get; set; } = new();

    public List<MitreTechniqueMapping> InsufficientEvidenceMappings { get; set; } = new();

    public List<UnmappedFinding> UnmappedFindings { get; set; } = new();

    public List<string> EvidenceIntegrityWarnings { get; set; } = new();

    public List<string> OverallLimitations { get; set; } = new();

    public bool IsReadOnly { get; set; } = true;
}

/// <summary>
/// Validation wrapper returned by <see cref="MitreMappingService.Map"/>.
/// </summary>
public sealed record MitreMappingBuildResult(
    bool IsValid,
    IReadOnlyList<string> ValidationErrors,
    MitreMappingResult? Result);
