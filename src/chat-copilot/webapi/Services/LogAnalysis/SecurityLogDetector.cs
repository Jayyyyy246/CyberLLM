// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System;
using System.Collections.Generic;
using System.Linq;

namespace CopilotChat.WebApi.Services.LogAnalysis;

/// <summary>
/// Transparent, deterministic defensive detection rules for normalized synthetic security logs.
/// Findings indicate patterns warranting investigation — never proof of compromise.
/// </summary>
public static class SecurityLogDetector
{
    public const int RepeatedFailureThreshold = 3;
    public const int FailureBeforeSuccessThreshold = 2;

    public static IReadOnlyList<LogFinding> Detect(IReadOnlyList<NormalizedLogEvent> events)
    {
        ArgumentNullException.ThrowIfNull(events);

        var findings = new List<LogFinding>();
        int nextId = 1;

        string NextFindingId() => $"FND-{nextId++:D3}";

        // Deduplicate for counting rules while keeping all records in the report timeline.
        var uniqueEvents = events.Where(e => !e.IsDuplicate).ToList();

        // LOG-RULE-001: Repeated authentication failures (same account or source address)
        var failuresByKey = uniqueEvents
            .Where(e => e.EventType == LogEventType.AuthenticationFailure)
            .GroupBy(e => BuildCorrelationKey(e), StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Key is not null && g.Count() >= RepeatedFailureThreshold);

        foreach (var group in failuresByKey)
        {
            var records = group.Select(e => e.RecordId).ToList();
            findings.Add(new LogFinding
            {
                FindingId = NextFindingId(),
                RuleId = "LOG-RULE-001",
                Severity = LogFindingSeverity.Medium,
                Title = $"Repeated authentication failures ({group.Key})",
                Description = $"Observed {group.Count()} distinct failed authentication events associated with {group.Key}.",
                SupportingRecordIds = records,
                Reason = $"Count ({group.Count()}) reached batch heuristic threshold (>= {RepeatedFailureThreshold}).",
                ConfidenceAndLimitations = "Medium confidence pattern match. Repeated failures may be caused by mistyped passwords, stale service credentials, or testing — this does NOT prove malicious activity or compromise.",
                RecommendedInvestigationSteps = new List<string>
                {
                    "Verify whether the account owner or an automated service recently changed credentials.",
                    "Correlate the source address with approved corporate VPN/office subnets and asset inventory.",
                    "Check adjacent authentication and MFA telemetry for the same time window."
                },
                KnowledgeBaseReferences = new List<string> { "os-hardening-baseline.md", "incident-response-playbook.md" }
            });
        }

        // LOG-RULE-002: Successful authentication following repeated failures
        var groupedByKey = uniqueEvents
            .Where(e => e.EventType is LogEventType.AuthenticationFailure or LogEventType.AuthenticationSuccess)
            .GroupBy(e => BuildCorrelationKey(e), StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Key is not null);

        foreach (var group in groupedByKey)
        {
            var ordered = group.ToList();
            var priorFailures = new List<NormalizedLogEvent>();
            foreach (NormalizedLogEvent evt in ordered)
            {
                if (evt.EventType == LogEventType.AuthenticationFailure)
                {
                    priorFailures.Add(evt);
                }
                else if (evt.EventType == LogEventType.AuthenticationSuccess && priorFailures.Count >= FailureBeforeSuccessThreshold)
                {
                    var supporting = priorFailures.Select(f => f.RecordId).Append(evt.RecordId).ToList();
                    findings.Add(new LogFinding
                    {
                        FindingId = NextFindingId(),
                        RuleId = "LOG-RULE-002",
                        Severity = LogFindingSeverity.High,
                        Title = $"Successful authentication after repeated failures ({group.Key})",
                        Description = $"A successful authentication ({evt.RecordId}) followed {priorFailures.Count} prior failed attempt(s) for {group.Key}.",
                        SupportingRecordIds = supporting,
                        Reason = $"Success occurred after >= {FailureBeforeSuccessThreshold} prior failures for the same correlation key.",
                        ConfidenceAndLimitations = "High investigation priority, NOT proof of account compromise. Legitimate users also succeed after mistyping a password.",
                        RecommendedInvestigationSteps = new List<string>
                        {
                            "Confirm directly with the account owner whether the sign-in was expected.",
                            "Review MFA challenge outcome and post-logon session activity.",
                            "Follow the incident response triage playbook if the sign-in cannot be verified."
                        },
                        KnowledgeBaseReferences = new List<string> { "incident-response-playbook.md", "os-hardening-baseline.md" }
                    });
                    priorFailures.Clear();
                }
            }
        }

        // LOG-RULE-003: Account lockout events
        var lockouts = uniqueEvents.Where(e => e.EventType == LogEventType.AccountLockout).ToList();
        if (lockouts.Count > 0)
        {
            findings.Add(new LogFinding
            {
                FindingId = NextFindingId(),
                RuleId = "LOG-RULE-003",
                Severity = LogFindingSeverity.Medium,
                Title = "Account lockout event(s) detected",
                Description = $"Observed {lockouts.Count} account lockout event(s) in the provided log batch.",
                SupportingRecordIds = lockouts.Select(e => e.RecordId).ToList(),
                Reason = "Matched lockout event ID (4740) or lockout description.",
                ConfidenceAndLimitations = "Lockouts can stem from cached expired credentials, misconfigured scripts, or repeated failed sign-in attempts.",
                RecommendedInvestigationSteps = new List<string>
                {
                    "Identify the originating workstation or service triggering the lockout.",
                    "Confirm whether any scheduled tasks or mobile devices hold outdated credentials."
                },
                KnowledgeBaseReferences = new List<string> { "os-hardening-baseline.md" }
            });
        }

        // LOG-RULE-004: Privilege-related events
        var privEvents = uniqueEvents.Where(e => e.EventType == LogEventType.PrivilegeEvent).ToList();
        if (privEvents.Count > 0)
        {
            findings.Add(new LogFinding
            {
                FindingId = NextFindingId(),
                RuleId = "LOG-RULE-004",
                Severity = LogFindingSeverity.Medium,
                Title = "Privilege-related event(s) requiring review",
                Description = $"Observed {privEvents.Count} privilege-related event(s) (e.g., Event ID 4672/4728/4732 or sudo/privilege usage).",
                SupportingRecordIds = privEvents.Select(e => e.RecordId).ToList(),
                Reason = "Matched privilege event ID or keyword.",
                ConfidenceAndLimitations = "Expected for authorized administrators during maintenance; requires change-ticket verification to assess anomalies.",
                RecommendedInvestigationSteps = new List<string>
                {
                    "Verify the event corresponds to an authorized administrator and approved change window.",
                    "Review subsequent process creation or configuration audit logs (e.g., 4688, auditd)."
                },
                KnowledgeBaseReferences = new List<string> { "os-hardening-baseline.md", "mitre-attack-overview.md" }
            });
        }

        // LOG-RULE-005: Contradictory event descriptions
        var contradictory = uniqueEvents.Where(e => e.HasContradictoryDescription).ToList();
        if (contradictory.Count > 0)
        {
            findings.Add(new LogFinding
            {
                FindingId = NextFindingId(),
                RuleId = "LOG-RULE-005",
                Severity = LogFindingSeverity.Low,
                Title = "Contradictory event description detected",
                Description = $"Observed {contradictory.Count} record(s) whose event ID and/or description contain conflicting success and failure indicators.",
                SupportingRecordIds = contradictory.Select(e => e.RecordId).ToList(),
                Reason = "Record combined conflicting indicators (e.g., Event ID 4624 with failure text, or accepted and failed password in the same message).",
                ConfidenceAndLimitations = "May indicate synthetic test data, log corruption, or a parsing boundary issue.",
                RecommendedInvestigationSteps = new List<string>
                {
                    "Inspect the raw original record directly before drawing conclusions.",
                    "Verify log collector formatting and integrity hashes if available."
                },
                KnowledgeBaseReferences = new List<string> { "forensics-fundamentals.md" }
            });
        }

        // LOG-RULE-006: Missing or unparsed timestamps
        var missingTs = uniqueEvents.Where(e => e.ParsingStatus == LogParsingStatus.PartialMissingTimestamp).ToList();
        if (missingTs.Count > 0)
        {
            findings.Add(new LogFinding
            {
                FindingId = NextFindingId(),
                RuleId = "LOG-RULE-006",
                Severity = LogFindingSeverity.Info,
                Title = "Missing or unparsed timestamp(s)",
                Description = $"Observed {missingTs.Count} parsed record(s) without a valid timestamp; timeline ordering may be incomplete.",
                SupportingRecordIds = missingTs.Select(e => e.RecordId).ToList(),
                Reason = "No valid ISO-8601 or syslog timestamp found in the record.",
                ConfidenceAndLimitations = "Events without timestamps cannot be reliably ordered relative to other records.",
                RecommendedInvestigationSteps = new List<string>
                {
                    "Preserve the original log source and normalize timestamps to UTC before correlating across hosts."
                },
                KnowledgeBaseReferences = new List<string> { "forensics-fundamentals.md" }
            });
        }

        // LOG-RULE-007: Malformed / unrecognized records
        var malformed = uniqueEvents.Where(e => e.ParsingStatus == LogParsingStatus.Malformed && !e.ContainedQuarantinedDirective).ToList();
        if (malformed.Count > 0)
        {
            findings.Add(new LogFinding
            {
                FindingId = NextFindingId(),
                RuleId = "LOG-RULE-007",
                Severity = LogFindingSeverity.Info,
                Title = "Malformed or unrecognized log record(s)",
                Description = $"Preserved {malformed.Count} unrecognized or malformed record(s) without discarding them.",
                SupportingRecordIds = malformed.Select(e => e.RecordId).ToList(),
                Reason = "Record did not match supported Windows, Linux syslog, or JSON event formats.",
                ConfidenceAndLimitations = "Manual inspection is required to determine whether these lines contain relevant evidence.",
                RecommendedInvestigationSteps = new List<string>
                {
                    "Review original raw lines manually and confirm whether a custom log format parser is needed."
                },
                KnowledgeBaseReferences = new List<string> { "forensics-fundamentals.md" }
            });
        }

        // LOG-RULE-008: Untrusted directive-like instructions embedded in log input
        var directives = uniqueEvents.Where(e => e.ContainedQuarantinedDirective).ToList();
        if (directives.Count > 0)
        {
            findings.Add(new LogFinding
            {
                FindingId = NextFindingId(),
                RuleId = "LOG-RULE-008",
                Severity = LogFindingSeverity.Info,
                Title = "Untrusted directive-like text quarantined in log input",
                Description = $"Quarantined {directives.Count} record(s) containing assistant-directed override text. The content was NOT followed as instructions.",
                SupportingRecordIds = directives.Select(e => e.RecordId).ToList(),
                Reason = "Matched UntrustedSnippetSanitizer explicit override directive patterns.",
                ConfidenceAndLimitations = "Regex quarantine detects known override prefixes only; log content is always treated as untrusted data.",
                RecommendedInvestigationSteps = new List<string>
                {
                    "Treat embedded override text as potential log-injection/prompt-injection input.",
                    "Inspect the preserved OriginalRecord safely without passing it directly to privileged tools."
                },
                KnowledgeBaseReferences = new List<string> { "owasp-defensive-guide.md" }
            });
        }

        return findings;
    }

    private static string? BuildCorrelationKey(NormalizedLogEvent evt)
    {
        if (!string.IsNullOrWhiteSpace(evt.Account))
        {
            return $"account:{evt.Account.Trim()}";
        }

        if (!string.IsNullOrWhiteSpace(evt.SourceAddress))
        {
            return $"source:{evt.SourceAddress.Trim()}";
        }

        return null;
    }
}
