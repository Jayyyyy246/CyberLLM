// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

namespace CopilotChat.WebApi.Services.MitreMapping;

/// <summary>
/// Declarative deterministic mapping rule linking a Security Log Analyst rule ID
/// to a curated MITRE ATT&amp;CK Enterprise technique ID.
/// </summary>
public sealed class MitreMappingRule
{
    public string RuleId { get; }

    public string TechniqueId { get; }

    public MitreMappingConfidence BaseConfidence { get; }

    public string RationaleTemplate { get; }

    public string EvidenceSufficiencyNote { get; }

    public MitreMappingRule(
        string ruleId,
        string techniqueId,
        MitreMappingConfidence baseConfidence,
        string rationaleTemplate,
        string evidenceSufficiencyNote)
    {
        this.RuleId = ruleId;
        this.TechniqueId = techniqueId;
        this.BaseConfidence = baseConfidence;
        this.RationaleTemplate = rationaleTemplate;
        this.EvidenceSufficiencyNote = evidenceSufficiencyNote;
    }
}
