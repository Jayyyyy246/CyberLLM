// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace CopilotChat.WebApi.Services.MitreMapping;

/// <summary>
/// Curated, versioned local subset of official MITRE ATT&amp;CK Enterprise techniques
/// aligned strictly to the existing CyberLLM Security Log Analyst detection rules.
/// </summary>
public static class MitreTechniqueCatalogue
{
    public const string Version = "Enterprise-v16.1-local-subset-1.0.0";
    public const string Source = "MITRE ATT&CK Enterprise Matrix (https://attack.mitre.org/)";

    private static readonly Regex TechniqueIdFormat = new(@"^T\d{4}(?:\.\d{3})?$", RegexOptions.Compiled);

    private static readonly IReadOnlyDictionary<string, MitreTechniqueDefinition> Techniques =
        new Dictionary<string, MitreTechniqueDefinition>(StringComparer.OrdinalIgnoreCase)
        {
            ["T1110"] = new MitreTechniqueDefinition
            {
                TechniqueId = "T1110",
                TechniqueName = "Brute Force",
                Tactic = "Credential Access",
                DefensiveDescription = "Adversaries may use brute force techniques to gain access to accounts when passwords are unknown or when password hashes are obtained.",
                DetectionContext = "Monitor authentication logs for repeated failed logon events (e.g., Windows Event ID 4625, Linux sshd Failed password) and account lockouts (Event ID 4740) correlated with accounts or source addresses.",
                DefensiveMitigationReferences = new List<string>
                {
                    "M1036 — Account Use Policies (lockout thresholds and cooldowns)",
                    "M1032 — Multi-factor Authentication",
                    "M1027 — Password Policies"
                },
                ReferenceUrl = "https://attack.mitre.org/techniques/T1110/",
                CatalogueVersion = Version,
                SourceAttribution = Source
            },
            ["T1078"] = new MitreTechniqueDefinition
            {
                TechniqueId = "T1078",
                TechniqueName = "Valid Accounts",
                Tactic = "Defense Evasion, Persistence, Privilege Escalation, Initial Access",
                DefensiveDescription = "Adversaries may obtain and abuse credentials of existing accounts as a means of gaining Initial Access, Persistence, Privilege Escalation, or Defense Evasion.",
                DetectionContext = "Review successful authentication events (e.g., Windows Event ID 4624, Linux sshd Accepted password) that follow unusual failure sequences, unexpected source addresses, or off-hours patterns.",
                DefensiveMitigationReferences = new List<string>
                {
                    "M1032 — Multi-factor Authentication",
                    "M1026 — Privileged Account Management",
                    "M1018 — User Account Management"
                },
                ReferenceUrl = "https://attack.mitre.org/techniques/T1078/",
                CatalogueVersion = Version,
                SourceAttribution = Source
            },
            ["T1548"] = new MitreTechniqueDefinition
            {
                TechniqueId = "T1548",
                TechniqueName = "Abuse Elevation Control Mechanism",
                Tactic = "Privilege Escalation, Defense Evasion",
                DefensiveDescription = "Adversaries may circumvent mechanisms designed to control elevated privileges to gain higher-level permissions.",
                DetectionContext = "Monitor privilege assignment and elevation audit events (e.g., sudo execution on Linux, Windows privilege assignment Event ID 4672/4728/4732) and verify against approved change tickets.",
                DefensiveMitigationReferences = new List<string>
                {
                    "M1026 — Privileged Account Management",
                    "M1028 — Operating System Configuration",
                    "M1018 — User Account Management"
                },
                ReferenceUrl = "https://attack.mitre.org/techniques/T1548/",
                CatalogueVersion = Version,
                SourceAttribution = Source
            }
        };

    public static bool IsValidTechniqueIdFormat(string? techniqueId)
    {
        return !string.IsNullOrWhiteSpace(techniqueId) && TechniqueIdFormat.IsMatch(techniqueId);
    }

    public static bool TryGet(string? techniqueId, out MitreTechniqueDefinition? definition)
    {
        if (string.IsNullOrWhiteSpace(techniqueId) || !IsValidTechniqueIdFormat(techniqueId))
        {
            definition = null;
            return false;
        }

        return Techniques.TryGetValue(techniqueId, out definition);
    }

    public static IReadOnlyList<MitreTechniqueDefinition> GetAll()
    {
        return Techniques.Values.OrderBy(t => t.TechniqueId, StringComparer.Ordinal).ToList();
    }
}
