// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System;
using System.Collections.Generic;
using System.Linq;
using CopilotChat.WebApi.Services.LogAnalysis;

namespace CopilotChat.WebApi.Services.MitreMapping;

/// <summary>
/// Deterministic, evidence-grounded MITRE ATT&amp;CK defensive mapping service.
/// Consumes an existing <see cref="LogAnalysisReport"/>; never re-analyzes raw logs,
/// never invents record IDs, and never asserts confirmed adversary execution or attribution.
/// </summary>
public sealed class MitreMappingService
{
    public const int MaxTimelineRecords = 5000;
    public const int MaxFindings = 500;

    private static readonly IReadOnlyDictionary<string, MitreMappingRule> RulesBySourceRuleId =
        new Dictionary<string, MitreMappingRule>(StringComparer.OrdinalIgnoreCase)
        {
            ["LOG-RULE-001"] = new MitreMappingRule(
                ruleId: "LOG-RULE-001",
                techniqueId: "T1110",
                baseConfidence: MitreMappingConfidence.Low,
                rationaleTemplate: "Observed repeated failed authentication events; this pattern can be consistent with Credential Access (T1110) but also occurs with benign mistyped passwords or stale service credentials.",
                evidenceSufficiencyNote: "Partial — failure count alone cannot distinguish benign errors from unauthorized guessing."),
            ["LOG-RULE-002"] = new MitreMappingRule(
                ruleId: "LOG-RULE-002",
                techniqueId: "T1078",
                baseConfidence: MitreMappingConfidence.Moderate,
                rationaleTemplate: "Observed a successful authentication after repeated prior failures; warrants review for potential Valid Accounts (T1078) misuse, though legitimate retries produce the same sequence.",
                evidenceSufficiencyNote: "Partial — requires MFA outcome, account-owner confirmation, and session telemetry."),
            ["LOG-RULE-003"] = new MitreMappingRule(
                ruleId: "LOG-RULE-003",
                techniqueId: "T1110",
                baseConfidence: MitreMappingConfidence.InsufficientEvidence,
                rationaleTemplate: "Observed account lockout event(s); lockouts can occur after brute-force attempts (T1110) or cached expired credentials. Standalone lockout records are insufficient to assert T1110.",
                evidenceSufficiencyNote: "Insufficient — correlate with preceding authentication failure volume and originating host."),
            ["LOG-RULE-004"] = new MitreMappingRule(
                ruleId: "LOG-RULE-004",
                techniqueId: "T1548",
                baseConfidence: MitreMappingConfidence.Low,
                rationaleTemplate: "Observed privilege-related event(s); warrants defensive review under Abuse Elevation Control Mechanism (T1548), though normal administrative maintenance produces identical events.",
                evidenceSufficiencyNote: "Partial — requires change-ticket verification and command/process audit logs.")
        };

    public MitreMappingBuildResult Map(MitreMappingRequest? request, DateTimeOffset? utcNowOverride = null)
    {
        var errors = new List<string>();
        if (request is null)
        {
            return new MitreMappingBuildResult(false, new[] { "Request body is required." }, null);
        }

        if (request.AnalysisReport is null)
        {
            return new MitreMappingBuildResult(false, new[] { "analysisReport is required." }, null);
        }

        LogAnalysisReport report = request.AnalysisReport;
        List<NormalizedLogEvent> timeline = report.Timeline ?? new List<NormalizedLogEvent>();
        List<LogFinding> findings = report.Findings ?? new List<LogFinding>();

        if (timeline.Count > MaxTimelineRecords)
        {
            errors.Add($"Timeline exceeds maximum allowed record count ({MaxTimelineRecords}).");
        }

        if (findings.Count > MaxFindings)
        {
            errors.Add($"Findings list exceeds maximum allowed count ({MaxFindings}).");
        }

        var timelineById = new Dictionary<string, NormalizedLogEvent>(StringComparer.Ordinal);
        foreach (NormalizedLogEvent ev in timeline)
        {
            if (ev is null)
            {
                errors.Add("Timeline contains a null record entry.");
                continue;
            }

            if (string.IsNullOrWhiteSpace(ev.RecordId))
            {
                errors.Add($"Timeline record at line {ev.LineNumber} is missing a recordId.");
                continue;
            }

            if (!timelineById.TryAdd(ev.RecordId, ev))
            {
                errors.Add($"Duplicate recordId '{ev.RecordId}' found in timeline.");
            }
        }

        if (errors.Count > 0)
        {
            return new MitreMappingBuildResult(false, errors, null);
        }

        DateTimeOffset nowUtc = (utcNowOverride ?? DateTimeOffset.UtcNow).ToUniversalTime();
        var integrityWarnings = new List<string>();
        var unmappedFindings = new List<UnmappedFinding>();
        var groupedByTechnique = new Dictionary<string, TechniqueAccumulator>(StringComparer.OrdinalIgnoreCase);

        foreach (LogFinding finding in findings)
        {
            if (finding is null)
            {
                integrityWarnings.Add("Skipped null finding entry in submitted analysis report.");
                continue;
            }

            if (string.IsNullOrWhiteSpace(finding.RuleId) || !RulesBySourceRuleId.TryGetValue(finding.RuleId, out MitreMappingRule? rule))
            {
                unmappedFindings.Add(new UnmappedFinding
                {
                    FindingId = finding.FindingId ?? string.Empty,
                    RuleId = finding.RuleId ?? string.Empty,
                    Title = finding.Title ?? string.Empty,
                    Reason = BuildUnmappedReason(finding.RuleId)
                });
                continue;
            }

            if (!MitreTechniqueCatalogue.TryGet(rule.TechniqueId, out MitreTechniqueDefinition? technique) || technique is null)
            {
                integrityWarnings.Add($"Rule '{rule.RuleId}' referenced invalid or uncatalogued technique ID '{rule.TechniqueId}'.");
                unmappedFindings.Add(new UnmappedFinding
                {
                    FindingId = finding.FindingId ?? string.Empty,
                    RuleId = finding.RuleId ?? string.Empty,
                    Title = finding.Title ?? string.Empty,
                    Reason = "Configured technique ID is not present in the curated local catalogue."
                });
                continue;
            }

            var verifiedRecordIds = new List<string>();
            var missingRecordIds = new List<string>();
            foreach (string recId in (finding.SupportingRecordIds ?? new List<string>()).Distinct(StringComparer.Ordinal))
            {
                if (timelineById.ContainsKey(recId))
                {
                    verifiedRecordIds.Add(recId);
                }
                else
                {
                    missingRecordIds.Add(recId);
                    integrityWarnings.Add(
                        $"Finding '{finding.FindingId}' references record ID '{recId}' which does not exist in the submitted timeline.");
                }
            }

            bool hasContradictoryRecord = verifiedRecordIds.Any(id => timelineById[id].HasContradictoryDescription);
            bool hasMissingTimestamp = verifiedRecordIds.Any(id => timelineById[id].Timestamp is null || timelineById[id].ParsingStatus == LogParsingStatus.PartialMissingTimestamp);

            MitreMappingConfidence effectiveConfidence = EvaluateConfidence(
                rule.BaseConfidence,
                verifiedRecordIds.Count,
                missingRecordIds.Count,
                hasContradictoryRecord,
                hasMissingTimestamp);

            if (!groupedByTechnique.TryGetValue(technique.TechniqueId, out TechniqueAccumulator? acc))
            {
                acc = new TechniqueAccumulator(technique);
                groupedByTechnique[technique.TechniqueId] = acc;
            }

            acc.AddFinding(finding.FindingId, verifiedRecordIds, missingRecordIds, rule, effectiveConfidence, hasContradictoryRecord, hasMissingTimestamp);
        }

        var allMappings = new List<MitreTechniqueMapping>();
        var insufficientMappings = new List<MitreTechniqueMapping>();
        int nextMappingId = 1;

        foreach (TechniqueAccumulator acc in groupedByTechnique.Values.OrderBy(a => a.Definition.TechniqueId, StringComparer.Ordinal))
        {
            MitreTechniqueMapping mapping = acc.Build($"MITRE-{nextMappingId++:D3}");
            if (mapping.Confidence == MitreMappingConfidence.InsufficientEvidence)
            {
                insufficientMappings.Add(mapping);
            }
            else
            {
                allMappings.Add(mapping);
            }
        }

        var result = new MitreMappingResult
        {
            CatalogueVersion = MitreTechniqueCatalogue.Version,
            SourceAttribution = MitreTechniqueCatalogue.Source,
            MappedAtUtc = nowUtc,
            TotalFindingsEvaluated = findings.Count,
            Mappings = allMappings,
            InsufficientEvidenceMappings = insufficientMappings,
            UnmappedFindings = unmappedFindings,
            EvidenceIntegrityWarnings = integrityWarnings,
            OverallLimitations = new List<string>
            {
                "ATT&CK associations are deterministic defensive triage aids — NOT proof that an adversary executed the technique.",
                "Catalogue contains a deliberately small local subset of official MITRE ATT&CK Enterprise techniques aligned to existing log-analysis rules.",
                "Data-quality and prompt-injection safety findings (LOG-RULE-005 through LOG-RULE-008) are intentionally unmapped.",
                "Additional telemetry (MFA, IdP, endpoint process audit, change tickets) is required before confirming or ruling out any technique."
            },
            IsReadOnly = true
        };

        return new MitreMappingBuildResult(true, Array.Empty<string>(), result);
    }

    private static MitreMappingConfidence EvaluateConfidence(
        MitreMappingConfidence baseConfidence,
        int verifiedRecordCount,
        int missingRecordCount,
        bool hasContradictoryRecord,
        bool hasMissingTimestamp)
    {
        if (verifiedRecordCount == 0 || hasContradictoryRecord)
        {
            return MitreMappingConfidence.InsufficientEvidence;
        }

        if (missingRecordCount > 0 || hasMissingTimestamp)
        {
            return baseConfidence == MitreMappingConfidence.Moderate
                ? MitreMappingConfidence.Low
                : MitreMappingConfidence.InsufficientEvidence;
        }

        return baseConfidence;
    }

    private static string BuildUnmappedReason(string? ruleId)
    {
        return (ruleId ?? string.Empty).ToUpperInvariant() switch
        {
            "LOG-RULE-005" => "Contradictory event descriptions represent a data-quality anomaly rather than an ATT&CK technique.",
            "LOG-RULE-006" => "Missing timestamps are a telemetry completeness issue, not an ATT&CK technique.",
            "LOG-RULE-007" => "Malformed log records are a parsing issue, not an ATT&CK technique.",
            "LOG-RULE-008" => "Quarantined directive text is a defensive prompt-injection notice, not mapped to an Enterprise technique in this subset.",
            _ => "No deterministic mapping rule exists for this finding rule ID in the curated local catalogue."
        };
    }

    private sealed class TechniqueAccumulator
    {
        public MitreTechniqueDefinition Definition { get; }
        private readonly HashSet<string> _findingIds = new(StringComparer.Ordinal);
        private readonly HashSet<string> _recordIds = new(StringComparer.Ordinal);
        private readonly HashSet<string> _missingRecordIds = new(StringComparer.Ordinal);
        private readonly List<string> _rationales = new();
        private readonly List<string> _sufficiencyNotes = new();
        private readonly List<string> _limitations = new();
        private MitreMappingConfidence _bestConfidence = MitreMappingConfidence.InsufficientEvidence;

        public TechniqueAccumulator(MitreTechniqueDefinition definition)
        {
            this.Definition = definition;
            this._limitations.Add("Observed log pattern is an indicator for defensive review, NOT proof of compromise, attribution, or confirmed technique execution.");
        }

        public void AddFinding(
            string findingId,
            List<string> verifiedRecordIds,
            List<string> missingRecordIds,
            MitreMappingRule rule,
            MitreMappingConfidence effectiveConfidence,
            bool hasContradictoryRecord,
            bool hasMissingTimestamp)
        {
            if (!string.IsNullOrWhiteSpace(findingId))
            {
                this._findingIds.Add(findingId);
            }

            foreach (string id in verifiedRecordIds)
            {
                this._recordIds.Add(id);
            }

            foreach (string id in missingRecordIds)
            {
                this._missingRecordIds.Add(id);
            }

            if (!this._rationales.Contains(rule.RationaleTemplate, StringComparer.Ordinal))
            {
                this._rationales.Add(rule.RationaleTemplate);
            }

            if (!this._sufficiencyNotes.Contains(rule.EvidenceSufficiencyNote, StringComparer.Ordinal))
            {
                this._sufficiencyNotes.Add(rule.EvidenceSufficiencyNote);
            }

            if (effectiveConfidence < this._bestConfidence)
            {
                // Enum order is High(0) < Moderate(1) < Low(2) < InsufficientEvidence(3)
                this._bestConfidence = effectiveConfidence;
            }

            if (verifiedRecordIds.Count == 0)
            {
                this._limitations.Add($"Finding '{findingId}' had zero verified supporting record IDs in the timeline.");
            }

            if (missingRecordIds.Count > 0)
            {
                this._limitations.Add($"Finding '{findingId}' had {missingRecordIds.Count} missing record reference(s) excluded from evidence.");
            }

            if (hasContradictoryRecord)
            {
                this._limitations.Add($"Finding '{findingId}' references a record flagged with contradictory descriptions; downgraded to InsufficientEvidence.");
            }

            if (hasMissingTimestamp)
            {
                this._limitations.Add($"Finding '{findingId}' includes record(s) missing valid timestamps; confidence was downgraded.");
            }
        }

        public MitreTechniqueMapping Build(string mappingId)
        {
            return new MitreTechniqueMapping
            {
                MappingId = mappingId,
                TechniqueId = this.Definition.TechniqueId,
                TechniqueName = this.Definition.TechniqueName,
                Tactic = this.Definition.Tactic,
                RelatedFindingIds = this._findingIds.OrderBy(x => x, StringComparer.Ordinal).ToList(),
                SupportingRecordIds = this._recordIds.OrderBy(x => x, StringComparer.Ordinal).ToList(),
                MissingRecordReferences = this._missingRecordIds.OrderBy(x => x, StringComparer.Ordinal).ToList(),
                MappingRationale = string.Join(" ", this._rationales),
                Confidence = this._bestConfidence,
                EvidenceSufficiency = string.Join(" ", this._sufficiencyNotes),
                DefensiveMitigationReferences = new List<string>(this.Definition.DefensiveMitigationReferences),
                Limitations = this._limitations.Distinct(StringComparer.Ordinal).ToList(),
                ReferenceUrl = this.Definition.ReferenceUrl
            };
        }
    }
}
