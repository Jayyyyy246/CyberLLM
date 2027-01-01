// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using CopilotChat.WebApi.Services.LogAnalysis;

namespace CopilotChat.WebApi.Services.IncidentReporting;

/// <summary>
/// Stateless, deterministic builder that transforms an existing <see cref="LogAnalysisReport"/>
/// into a structured, evidence-grounded <see cref="IncidentReport"/>.
/// Does not re-analyze raw logs, invoke an LLM, or claim proof of compromise.
/// </summary>
public sealed class IncidentReportBuilder
{
    public const int MaxTimelineRecords = 5000;
    public const int MaxFindings = 500;
    public const int MaxTitleLength = 200;
    public const int MaxScopeLength = 500;
    public const int MaxFieldLength = 16384;

    public IncidentReportBuildResult Build(IncidentReportRequest? request, DateTimeOffset? utcNowOverride = null)
    {
        var errors = new List<string>();
        if (request is null)
        {
            return new IncidentReportBuildResult(false, new[] { "Request body is required." }, null);
        }

        if (request.AnalysisReport is null)
        {
            return new IncidentReportBuildResult(false, new[] { "analysisReport is required." }, null);
        }

        LogAnalysisReport source = request.AnalysisReport;
        List<NormalizedLogEvent> timeline = source.Timeline ?? new List<NormalizedLogEvent>();
        List<LogFinding> findings = source.Findings ?? new List<LogFinding>();

        if (timeline.Count > MaxTimelineRecords)
        {
            errors.Add($"Timeline exceeds maximum allowed record count ({MaxTimelineRecords}).");
        }

        if (findings.Count > MaxFindings)
        {
            errors.Add($"Findings list exceeds maximum allowed count ({MaxFindings}).");
        }

        if (!string.IsNullOrEmpty(request.IncidentTitle) && request.IncidentTitle.Length > MaxTitleLength)
        {
            errors.Add($"incidentTitle exceeds maximum allowed length ({MaxTitleLength} characters).");
        }

        if (!string.IsNullOrEmpty(request.AnalysisScope) && request.AnalysisScope.Length > MaxScopeLength)
        {
            errors.Add($"analysisScope exceeds maximum allowed length ({MaxScopeLength} characters).");
        }

        var seenRecordIds = new HashSet<string>(StringComparer.Ordinal);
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
            }
            else if (!seenRecordIds.Add(ev.RecordId))
            {
                errors.Add($"Duplicate recordId '{ev.RecordId}' found in timeline.");
            }

            if (ev.OriginalRecord is { Length: > MaxFieldLength } || ev.Description is { Length: > MaxFieldLength })
            {
                errors.Add($"Timeline record '{ev.RecordId}' exceeds maximum field length ({MaxFieldLength} characters).");
            }
        }

        if (errors.Count > 0)
        {
            return new IncidentReportBuildResult(false, errors, null);
        }

        DateTimeOffset nowUtc = (utcNowOverride ?? DateTimeOffset.UtcNow).ToUniversalTime();
        string reportId = $"IR-{nowUtc:yyyyMMdd}-{Guid.NewGuid().ToString("N").Substring(0, 8).ToUpperInvariant()}";

        var validRecordIds = timeline
            .Where(e => !string.IsNullOrWhiteSpace(e.RecordId))
            .Select(e => e.RecordId)
            .ToHashSet(StringComparer.Ordinal);

        var timelineEntries = OrderTimeline(timeline);
        var integrityWarnings = new List<string>();
        var incidentFindings = ValidateFindings(findings, validRecordIds, integrityWarnings);

        LogFindingSeverity? highestSeverity = incidentFindings.Count > 0
            ? incidentFindings.Max(f => f.Severity)
            : null;

        int parsedCount = timelineEntries.Count(e => e.ParsingStatus == LogParsingStatus.Parsed);
        int missingTimestampCount = timelineEntries.Count(e => e.ParsingStatus == LogParsingStatus.PartialMissingTimestamp || e.Timestamp is null);
        int malformedCount = timelineEntries.Count(e => e.ParsingStatus == LogParsingStatus.Malformed);
        int duplicateCount = timelineEntries.Count(e => e.IsDuplicate);
        int quarantinedCount = timelineEntries.Count(e => e.ContainedQuarantinedDirective);
        int contradictoryCount = timelineEntries.Count(e => e.HasContradictoryDescription);

        string title = !string.IsNullOrWhiteSpace(request.IncidentTitle)
            ? request.IncidentTitle.Trim()
            : BuildDefaultTitle(incidentFindings, timelineEntries.Count);

        string scope = !string.IsNullOrWhiteSpace(request.AnalysisScope)
            ? request.AnalysisScope.Trim()
            : "Read-only defensive assessment of user-provided security log analysis output. No live systems, host logs, or external APIs were accessed.";

        // Deterministically re-derive executive summary from validated data instead of trusting client text.
        string execSummary = BuildExecutiveSummary(
            timelineEntries.Count,
            parsedCount,
            missingTimestampCount,
            malformedCount,
            duplicateCount,
            quarantinedCount,
            incidentFindings.Count,
            highestSeverity);

        string overallAssessment = BuildOverallAssessment(timelineEntries.Count, incidentFindings, highestSeverity, integrityWarnings.Count);

        var confirmedFacts = BuildConfirmedFacts(timelineEntries, incidentFindings, parsedCount, missingTimestampCount, malformedCount, duplicateCount, quarantinedCount, contradictoryCount);
        var hypotheses = BuildHypotheses(incidentFindings);

        var evidenceGaps = BuildEvidenceGaps(timelineEntries, missingTimestampCount, malformedCount, duplicateCount, quarantinedCount, contradictoryCount, integrityWarnings);
        var unresolvedQuestions = BuildUnresolvedQuestions(incidentFindings, missingTimestampCount, malformedCount, contradictoryCount);

        var recommendedSteps = incidentFindings
            .SelectMany(f => f.RecommendedInvestigationSteps)
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (recommendedSteps.Count == 0 && timelineEntries.Count > 0)
        {
            recommendedSteps.Add("Verify log completeness and time synchronization before closing triage.");
            recommendedSteps.Add("Correlate submitted records with additional authorized telemetry sources if suspicious activity is suspected.");
        }

        var kbRefs = incidentFindings
            .SelectMany(f => f.KnowledgeBaseReferences)
            .Concat(source.RelevantKnowledgeBaseReferences ?? Enumerable.Empty<string>())
            .Where(r => !string.IsNullOrWhiteSpace(r))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(r => r, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var limitations = new List<string>
        {
            "Report is generated deterministically from a pre-computed LogAnalysisReport; no raw logs were re-parsed or re-scored.",
            "Analysis is strictly read-only on user-provided synthetic or exported data; no host logs, network devices, or live accounts were queried.",
            "Client-supplied executive summaries are intentionally NOT reused as verified evidence; metrics and facts are recomputed from validated timeline and finding entries.",
            "Pattern-based detection rules reflect batch-level heuristics and cannot independently prove malicious intent, account compromise, or attribution."
        };

        if (source.UncertaintiesAndLimitations is { Count: > 0 })
        {
            foreach (string lim in source.UncertaintiesAndLimitations)
            {
                if (!string.IsNullOrWhiteSpace(lim) && !limitations.Contains(lim, StringComparer.OrdinalIgnoreCase))
                {
                    limitations.Add(lim);
                }
            }
        }

        string conclusion = BuildConclusion(timelineEntries.Count, incidentFindings, highestSeverity, integrityWarnings.Count);

        var report = new IncidentReport
        {
            ReportId = reportId,
            CreatedAtUtc = nowUtc,
            IncidentTitle = title,
            ExecutiveSummary = execSummary,
            OverallAssessment = overallAssessment,
            AnalysisScope = scope,
            TotalAnalyzedRecords = timelineEntries.Count,
            FindingCount = incidentFindings.Count,
            HighestObservedSeverity = highestSeverity,
            Findings = incidentFindings,
            Timeline = timelineEntries,
            ConfirmedFacts = confirmedFacts,
            Hypotheses = hypotheses,
            RecommendedInvestigationSteps = recommendedSteps,
            RelevantKnowledgeBaseReferences = kbRefs,
            UnresolvedQuestions = unresolvedQuestions,
            EvidenceGaps = evidenceGaps,
            Limitations = limitations,
            EvidenceIntegrityWarnings = integrityWarnings,
            Conclusion = conclusion,
            IsReadOnly = true
        };

        report.MarkdownReport = RenderMarkdown(report);
        return new IncidentReportBuildResult(true, Array.Empty<string>(), report);
    }

    private static List<IncidentTimelineEntry> OrderTimeline(List<NormalizedLogEvent> source)
    {
        return source
            .OrderBy(e => e.Timestamp.HasValue ? 0 : 1)
            .ThenBy(e => e.Timestamp ?? DateTimeOffset.MaxValue)
            .ThenBy(e => e.LineNumber)
            .ThenBy(e => e.RecordId, StringComparer.Ordinal)
            .Select(e => new IncidentTimelineEntry
            {
                RecordId = e.RecordId,
                LineNumber = e.LineNumber,
                Timestamp = e.Timestamp?.ToUniversalTime(),
                Platform = e.Platform,
                EventId = e.EventId,
                EventType = e.EventType,
                Description = e.Description ?? string.Empty,
                ParsingStatus = e.ParsingStatus,
                IsDuplicate = e.IsDuplicate,
                ContainedQuarantinedDirective = e.ContainedQuarantinedDirective,
                HasContradictoryDescription = e.HasContradictoryDescription
            })
            .ToList();
    }

    private static List<IncidentFinding> ValidateFindings(
        List<LogFinding> findings,
        HashSet<string> validRecordIds,
        List<string> integrityWarnings)
    {
        var result = new List<IncidentFinding>();
        foreach (LogFinding f in findings)
        {
            if (f is null)
            {
                integrityWarnings.Add("Skipped null finding entry in submitted analysis report.");
                continue;
            }

            var verifiedIds = new List<string>();
            var missingIds = new List<string>();
            foreach (string id in (f.SupportingRecordIds ?? new List<string>()).Distinct(StringComparer.Ordinal))
            {
                if (validRecordIds.Contains(id))
                {
                    verifiedIds.Add(id);
                }
                else
                {
                    missingIds.Add(id);
                    integrityWarnings.Add(
                        $"Finding '{f.FindingId}' references record ID '{id}' which does not exist in the submitted timeline.");
                }
            }

            result.Add(new IncidentFinding
            {
                FindingId = f.FindingId ?? string.Empty,
                RuleId = f.RuleId ?? string.Empty,
                Severity = f.Severity,
                Title = f.Title ?? string.Empty,
                Description = f.Description ?? string.Empty,
                Reason = f.Reason ?? string.Empty,
                ConfidenceAndLimitations = f.ConfidenceAndLimitations ?? string.Empty,
                SupportingRecordIds = verifiedIds,
                MissingRecordReferences = missingIds,
                RecommendedInvestigationSteps = (f.RecommendedInvestigationSteps ?? new List<string>())
                    .Where(s => !string.IsNullOrWhiteSpace(s))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList(),
                KnowledgeBaseReferences = (f.KnowledgeBaseReferences ?? new List<string>())
                    .Where(r => !string.IsNullOrWhiteSpace(r))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList()
            });
        }

        return result;
    }

    private static string BuildDefaultTitle(List<IncidentFinding> findings, int totalRecords)
    {
        if (totalRecords == 0)
        {
            return "Empty Log Analysis — No Records Submitted";
        }

        if (findings.Count == 0)
        {
            return "Security Log Triage Report — No Rule Triggers Observed";
        }

        IncidentFinding top = findings.OrderByDescending(f => f.Severity).First();
        string baseTitle = !string.IsNullOrWhiteSpace(top.Title)
            ? top.Title
            : $"Finding {top.FindingId}";
        return findings.Count > 1
            ? $"Security Triage Report: {baseTitle} (+{findings.Count - 1} more)"
            : $"Security Triage Report: {baseTitle}";
    }

    private static string BuildExecutiveSummary(
        int totalRecords,
        int parsedRecords,
        int missingTimestamps,
        int malformedRecords,
        int duplicateRecords,
        int quarantinedRecords,
        int findingCount,
        LogFindingSeverity? highestSeverity)
    {
        string severityLabel = highestSeverity?.ToString() ?? "None";
        return $"Deterministic, read-only incident report compiled from {totalRecords} timeline record(s) " +
               $"({parsedRecords} parsed, {missingTimestamps} missing timestamp, {malformedRecords} malformed, " +
               $"{duplicateRecords} duplicate, {quarantinedRecords} quarantined directive(s)) and " +
               $"{findingCount} finding(s). Highest observed finding severity: {severityLabel}. " +
               "All items require human triage; this report does not confirm a breach or compromise.";
    }

    private static string BuildOverallAssessment(
        int totalRecords,
        List<IncidentFinding> findings,
        LogFindingSeverity? highestSeverity,
        int integrityWarningCount)
    {
        if (totalRecords == 0)
        {
            return "Insufficient evidence — zero records were provided for assessment.";
        }

        if (findings.Count == 0)
        {
            return "No deterministic detection rules triggered on the available records. Absence of findings does not guarantee absence of risk.";
        }

        string integrityNote = integrityWarningCount > 0
            ? $" Note: {integrityWarningCount} evidence-integrity warning(s) were recorded."
            : string.Empty;

        return highestSeverity switch
        {
            LogFindingSeverity.High =>
                $"Priority human review recommended (highest observed severity: High). Observed patterns are NOT proof of compromise.{integrityNote}",
            LogFindingSeverity.Medium =>
                $"Moderate triage priority (highest observed severity: Medium). Verify observed patterns against authorized activity.{integrityNote}",
            LogFindingSeverity.Low =>
                $"Low triage priority (highest observed severity: Low). Review data-quality or minor anomalies.{integrityNote}",
            _ =>
                $"Informational review only (highest observed severity: Info).{integrityNote}"
        };
    }

    private static List<ConfirmedFact> BuildConfirmedFacts(
        List<IncidentTimelineEntry> timeline,
        List<IncidentFinding> findings,
        int parsedCount,
        int missingTimestampCount,
        int malformedCount,
        int duplicateCount,
        int quarantinedCount,
        int contradictoryCount)
    {
        var facts = new List<ConfirmedFact>();
        int idx = 1;

        var allRecordIds = timeline.Select(e => e.RecordId).ToList();
        facts.Add(new ConfirmedFact
        {
            FactId = $"FACT-{idx++:000}",
            Statement = $"The submitted analysis report contains {timeline.Count} timeline record(s): " +
                        $"{parsedCount} parsed, {missingTimestampCount} missing timestamp, {malformedCount} malformed, " +
                        $"{duplicateCount} duplicate, {quarantinedCount} containing quarantined directive text.",
            SupportingRecordIds = allRecordIds
        });

        foreach (IncidentFinding f in findings)
        {
            if (f.SupportingRecordIds.Count == 0)
            {
                continue;
            }

            facts.Add(new ConfirmedFact
            {
                FactId = $"FACT-{idx++:000}",
                Statement = $"Rule {f.RuleId} ({f.Severity}) triggered finding {f.FindingId}: {f.Title}.",
                SupportingRecordIds = new List<string>(f.SupportingRecordIds),
                SupportingFindingIds = new List<string> { f.FindingId }
            });
        }

        if (contradictoryCount > 0)
        {
            facts.Add(new ConfirmedFact
            {
                FactId = $"FACT-{idx++:000}",
                Statement = $"{contradictoryCount} record(s) were flagged with contradictory descriptions.",
                SupportingRecordIds = timeline.Where(e => e.HasContradictoryDescription).Select(e => e.RecordId).ToList()
            });
        }

        return facts;
    }

    private static List<IncidentHypothesis> BuildHypotheses(List<IncidentFinding> findings)
    {
        var hypotheses = new List<IncidentHypothesis>();
        int idx = 1;

        foreach (IncidentFinding f in findings)
        {
            string rule = f.RuleId.ToUpperInvariant();
            if (rule == "LOG-RULE-001")
            {
                hypotheses.Add(new IncidentHypothesis
                {
                    HypothesisId = $"HYP-{idx++:000}",
                    Statement = $"UNCONFIRMED: Repeated authentication failures in {f.FindingId} could reflect benign causes (mistyped credentials, stale service token) OR unauthorized credential-guessing attempts.",
                    IsUnconfirmed = true,
                    MotivatingRecordIds = new List<string>(f.SupportingRecordIds),
                    MotivatingFindingIds = new List<string> { f.FindingId },
                    RequiredAdditionalEvidence = new List<string>
                    {
                        "Identity provider (IdP) logs and MFA challenge telemetry for the same time window.",
                        "Confirmation from the account owner or service owner regarding recent credential changes.",
                        "Source IP reputation and internal VPN/asset ownership mapping."
                    }
                });
            }
            else if (rule == "LOG-RULE-002")
            {
                hypotheses.Add(new IncidentHypothesis
                {
                    HypothesisId = $"HYP-{idx++:000}",
                    Statement = $"UNCONFIRMED: Authentication success following prior failures in {f.FindingId} could reflect a legitimate user finally entering the right password OR an unauthorized sign-in requiring immediate verification.",
                    IsUnconfirmed = true,
                    MotivatingRecordIds = new List<string>(f.SupportingRecordIds),
                    MotivatingFindingIds = new List<string> { f.FindingId },
                    RequiredAdditionalEvidence = new List<string>
                    {
                        "Verification with the account owner that the sign-in was expected.",
                        "Post-authentication session telemetry, process creation, and resource access logs.",
                        "MFA outcome and device compliance status."
                    }
                });
            }
            else if (rule == "LOG-RULE-003")
            {
                hypotheses.Add(new IncidentHypothesis
                {
                    HypothesisId = $"HYP-{idx++:000}",
                    Statement = $"UNCONFIRMED: Account lockout in {f.FindingId} could be caused by cached expired credentials OR repeated unauthorized sign-in attempts.",
                    IsUnconfirmed = true,
                    MotivatingRecordIds = new List<string>(f.SupportingRecordIds),
                    MotivatingFindingIds = new List<string> { f.FindingId },
                    RequiredAdditionalEvidence = new List<string>
                    {
                        "Preceding authentication failure logs from the originating workstation or service.",
                        "Scheduled task / mobile device credential-sync check with the account owner."
                    }
                });
            }
            else if (rule == "LOG-RULE-004")
            {
                hypotheses.Add(new IncidentHypothesis
                {
                    HypothesisId = $"HYP-{idx++:000}",
                    Statement = $"UNCONFIRMED: Privilege-related activity in {f.FindingId} could represent authorized administrative work OR unexpected privilege usage requiring review.",
                    IsUnconfirmed = true,
                    MotivatingRecordIds = new List<string>(f.SupportingRecordIds),
                    MotivatingFindingIds = new List<string> { f.FindingId },
                    RequiredAdditionalEvidence = new List<string>
                    {
                        "Approved change-management or maintenance ticket matching the event timeframe.",
                        "Parent process / command audit records and target resource details."
                    }
                });
            }
            else if (rule == "LOG-RULE-005")
            {
                hypotheses.Add(new IncidentHypothesis
                {
                    HypothesisId = $"HYP-{idx++:000}",
                    Statement = $"UNCONFIRMED: Contradictory event descriptions in {f.FindingId} could indicate a logging pipeline formatting defect OR tampered/spoofed log content.",
                    IsUnconfirmed = true,
                    MotivatingRecordIds = new List<string>(f.SupportingRecordIds),
                    MotivatingFindingIds = new List<string> { f.FindingId },
                    RequiredAdditionalEvidence = new List<string>
                    {
                        "Raw unparsed source log export from the originating collector.",
                        "Parser schema and log-forwarding agent integrity verification."
                    }
                });
            }
        }

        return hypotheses;
    }

    private static List<string> BuildEvidenceGaps(
        List<IncidentTimelineEntry> timeline,
        int missingTimestampCount,
        int malformedCount,
        int duplicateCount,
        int quarantinedCount,
        int contradictoryCount,
        List<string> integrityWarnings)
    {
        var gaps = new List<string>();
        if (timeline.Count == 0)
        {
            gaps.Add("No timeline records were available to establish sequence or scope.");
        }

        if (missingTimestampCount > 0)
        {
            gaps.Add($"{missingTimestampCount} record(s) lack timestamps; chronological ordering for those records cannot be established reliably.");
        }

        if (malformedCount > 0)
        {
            gaps.Add($"{malformedCount} record(s) could not be parsed cleanly and may omit relevant context.");
        }

        if (duplicateCount > 0)
        {
            gaps.Add($"{duplicateCount} duplicate record(s) were detected; verify collector deduplication settings.");
        }

        if (quarantinedCount > 0)
        {
            gaps.Add($"{quarantinedCount} record(s) contained quarantined instruction-like text and were treated strictly as untrusted data.");
        }

        if (contradictoryCount > 0)
        {
            gaps.Add($"{contradictoryCount} record(s) contained contradictory descriptions requiring raw source verification.");
        }

        if (integrityWarnings.Count > 0)
        {
            gaps.Add($"{integrityWarnings.Count} finding-to-record reference mismatch(es) were detected during report validation.");
        }

        if (gaps.Count == 0)
        {
            gaps.Add("External context (MFA logs, endpoint telemetry, asset inventory, change tickets) is not included in this standalone log batch.");
        }

        return gaps;
    }

    private static List<string> BuildUnresolvedQuestions(
        List<IncidentFinding> findings,
        int missingTimestampCount,
        int malformedCount,
        int contradictoryCount)
    {
        var questions = new List<string>();
        if (findings.Any(f => f.RuleId.Equals("LOG-RULE-001", StringComparison.OrdinalIgnoreCase) || f.RuleId.Equals("LOG-RULE-002", StringComparison.OrdinalIgnoreCase)))
        {
            questions.Add("Were the observed authentication attempts initiated by the authorized account owner or a known service?");
        }

        if (findings.Any(f => f.RuleId.Equals("LOG-RULE-004", StringComparison.OrdinalIgnoreCase)))
        {
            questions.Add("Is there an approved change ticket covering the observed privilege-related event(s)?");
        }

        if (missingTimestampCount > 0)
        {
            questions.Add("What is the authoritative UTC timestamp for records missing timestamp fields?");
        }

        if (malformedCount > 0 || contradictoryCount > 0)
        {
            questions.Add("Do original unparsed collector logs resolve the malformed or contradictory records?");
        }

        if (questions.Count == 0)
        {
            questions.Add("Are additional log sources available to confirm whether the submitted batch represents complete coverage for the review window?");
        }

        return questions;
    }

    private static string BuildConclusion(
        int totalRecords,
        List<IncidentFinding> findings,
        LogFindingSeverity? highestSeverity,
        int integrityWarningCount)
    {
        if (totalRecords == 0)
        {
            return "No conclusion can be drawn because no log records were supplied. Submit analyzed log records to generate an evidence-grounded report.";
        }

        if (findings.Count == 0)
        {
            return "Based solely on the submitted analysis report, no deterministic rule triggers were identified. Retain normal monitoring and verify coverage before closing review.";
        }

        string integrityClause = integrityWarningCount > 0
            ? $" Evidence-integrity warnings ({integrityWarningCount}) further limit confidence."
            : string.Empty;

        return $"Based solely on the available evidence ({totalRecords} record(s), {findings.Count} finding(s), highest severity: {highestSeverity}), " +
               "human investigation is warranted for the flagged patterns. " +
               "Available evidence does NOT establish a confirmed breach, account compromise, successful attack, or attribution to a specific actor." +
               integrityClause;
    }

    private static string EscapeMarkdownCell(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return "—";
        }

        return value
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("|", "\\|", StringComparison.Ordinal)
            .Replace("\r\n", " ", StringComparison.Ordinal)
            .Replace("\n", " ", StringComparison.Ordinal)
            .Replace("\r", " ", StringComparison.Ordinal);
    }

    private static string RenderMarkdown(IncidentReport report)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"# {report.IncidentTitle}");
        sb.AppendLine();
        sb.AppendLine("## Incident Overview");
        sb.AppendLine();
        sb.AppendLine($"- **Report ID:** `{report.ReportId}`");
        sb.AppendLine($"- **Created (UTC):** {report.CreatedAtUtc:O}");
        sb.AppendLine($"- **Mode:** Read-only defensive triage");
        sb.AppendLine($"- **Analysis Scope:** {report.AnalysisScope}");
        sb.AppendLine($"- **Analyzed Records:** {report.TotalAnalyzedRecords}");
        sb.AppendLine($"- **Findings:** {report.FindingCount}");
        sb.AppendLine($"- **Highest Observed Severity:** {report.HighestObservedSeverity?.ToString() ?? "None"}");
        sb.AppendLine();
        sb.AppendLine($"**Executive Summary:** {report.ExecutiveSummary}");
        sb.AppendLine();
        sb.AppendLine($"**Overall Assessment:** {report.OverallAssessment}");
        sb.AppendLine();

        if (report.EvidenceIntegrityWarnings.Count > 0)
        {
            sb.AppendLine("## Evidence Integrity Warnings");
            sb.AppendLine();
            foreach (string warning in report.EvidenceIntegrityWarnings)
            {
                sb.AppendLine($"- {warning}");
            }
            sb.AppendLine();
        }

        sb.AppendLine("## Confirmed Facts");
        sb.AppendLine();
        foreach (ConfirmedFact fact in report.ConfirmedFacts)
        {
            string refs = fact.SupportingRecordIds.Count > 0
                ? $" (Records: {string.Join(", ", fact.SupportingRecordIds)})"
                : string.Empty;
            sb.AppendLine($"- **{fact.FactId}:** {fact.Statement}{refs}");
        }
        sb.AppendLine();

        sb.AppendLine("## Hypotheses (Unconfirmed)");
        sb.AppendLine();
        if (report.Hypotheses.Count == 0)
        {
            sb.AppendLine("_No interpretive hypotheses generated from available findings._");
        }
        else
        {
            foreach (IncidentHypothesis hyp in report.Hypotheses)
            {
                string refs = hyp.MotivatingRecordIds.Count > 0
                    ? string.Join(", ", hyp.MotivatingRecordIds)
                    : "None";
                sb.AppendLine($"- **{hyp.HypothesisId}:** {hyp.Statement} (Motivating records: {refs})");
                foreach (string needed in hyp.RequiredAdditionalEvidence)
                {
                    sb.AppendLine($"  - Needed evidence: {needed}");
                }
            }
        }
        sb.AppendLine();

        sb.AppendLine("## Evidence-Backed Findings");
        sb.AppendLine();
        if (report.Findings.Count == 0)
        {
            sb.AppendLine("_No deterministic findings reported._");
        }
        else
        {
            foreach (IncidentFinding f in report.Findings)
            {
                sb.AppendLine($"### {f.FindingId} — {f.Title} ({f.Severity})");
                sb.AppendLine($"- **Rule ID:** `{f.RuleId}`");
                sb.AppendLine($"- **Description:** {f.Description}");
                sb.AppendLine($"- **Reason:** {f.Reason}");
                sb.AppendLine($"- **Confidence & Limitations:** {f.ConfidenceAndLimitations}");
                sb.AppendLine($"- **Supporting Record IDs:** {(f.SupportingRecordIds.Count > 0 ? string.Join(", ", f.SupportingRecordIds) : "None verified")}");
                if (f.MissingRecordReferences.Count > 0)
                {
                    sb.AppendLine($"- **Missing Record References:** {string.Join(", ", f.MissingRecordReferences)}");
                }
                if (f.RecommendedInvestigationSteps.Count > 0)
                {
                    sb.AppendLine("- **Recommended Investigation Steps:**");
                    foreach (string step in f.RecommendedInvestigationSteps)
                    {
                        sb.AppendLine($"  - {step}");
                    }
                }
                sb.AppendLine();
            }
        }

        sb.AppendLine("## Event Timeline");
        sb.AppendLine();
        if (report.Timeline.Count == 0)
        {
            sb.AppendLine("_No timeline records available._");
        }
        else
        {
            sb.AppendLine("| Record ID | Timestamp (UTC) | Platform | Event ID | Type | Description | Status |");
            sb.AppendLine("| --- | --- | --- | --- | --- | --- | --- |");
            foreach (IncidentTimelineEntry ev in report.Timeline)
            {
                string ts = ev.Timestamp.HasValue ? ev.Timestamp.Value.ToString("O") : "Missing timestamp";
                sb.AppendLine(
                    $"| {EscapeMarkdownCell(ev.RecordId)} | {EscapeMarkdownCell(ts)} | {ev.Platform} | " +
                    $"{EscapeMarkdownCell(ev.EventId)} | {ev.EventType} | {EscapeMarkdownCell(ev.Description)} | {ev.ParsingStatus} |");
            }
        }
        sb.AppendLine();

        sb.AppendLine("## Investigation Recommendations");
        sb.AppendLine();
        foreach (string step in report.RecommendedInvestigationSteps)
        {
            sb.AppendLine($"- {step}");
        }
        sb.AppendLine();

        sb.AppendLine("## Unresolved Questions");
        sb.AppendLine();
        foreach (string q in report.UnresolvedQuestions)
        {
            sb.AppendLine($"- {q}");
        }
        sb.AppendLine();

        sb.AppendLine("## Evidence Gaps & Limitations");
        sb.AppendLine();
        foreach (string gap in report.EvidenceGaps)
        {
            sb.AppendLine($"- **Gap:** {gap}");
        }
        foreach (string lim in report.Limitations)
        {
            sb.AppendLine($"- **Limitation:** {lim}");
        }
        sb.AppendLine();

        if (report.RelevantKnowledgeBaseReferences.Count > 0)
        {
            sb.AppendLine("## Knowledge-Base References");
            sb.AppendLine();
            foreach (string kb in report.RelevantKnowledgeBaseReferences)
            {
                sb.AppendLine($"- `{kb}`");
            }
            sb.AppendLine();
        }

        sb.AppendLine("## Conclusion");
        sb.AppendLine();
        sb.AppendLine(report.Conclusion);

        return sb.ToString();
    }
}
