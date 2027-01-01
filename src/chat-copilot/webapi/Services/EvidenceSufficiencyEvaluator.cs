// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using CopilotChat.WebApi.Models.Storage;

namespace CopilotChat.WebApi.Services;

/// <summary>
/// Outcome of second-stage deterministic evidence sufficiency assessment.
/// Distinguishes semantic similarity (Stage 1) from actual answer support (Stage 2).
/// </summary>
public enum EvidenceSufficiencyStatus
{
    /// <summary>
    /// Retrieved evidence explicitly covers the requested subject and answer type with no conflict.
    /// </summary>
    Sufficient,

    /// <summary>
    /// Retrieved documents may be semantically related, but the requested subject or fact is absent.
    /// </summary>
    Insufficient,

    /// <summary>
    /// Retrieved evidence partially matches the question but is incomplete or unclear.
    /// </summary>
    Ambiguous,

    /// <summary>
    /// Two or more retrieved documents contain incompatible values for the same subject/unit.
    /// </summary>
    Conflicting
}

/// <summary>
/// Question category detected for answer-type support checks.
/// </summary>
public enum QuestionType
{
    GeneralFact,
    TimeframeOrDate,
    NumericOrMeasurement,
    RoleOrOwner,
    ProcessOrSequence,
    Definition
}

/// <summary>
/// Result of running <see cref="EvidenceSufficiencyEvaluator.Evaluate"/>.
/// </summary>
public sealed record EvidenceSufficiencyResult(
    EvidenceSufficiencyStatus Status,
    QuestionType DetectedQuestionType,
    IReadOnlyList<CitationSource> SupportingCitations,
    string Reason,
    string? UserFacingMessage = null)
{
    public bool IsSufficient => this.Status == EvidenceSufficiencyStatus.Sufficient;
}

/// <summary>
/// Lightweight, deterministic second-stage evidence sufficiency engine.
/// Evaluates whether retrieved <see cref="CitationSource"/> snippets actually support
/// the requested question (subject coverage, answer-type cues, and cross-document conflicts)
/// rather than relying solely on embedding cosine similarity.
/// </summary>
public static class EvidenceSufficiencyEvaluator
{
    public const string DefaultInsufficientMessage =
        "The retrieved documents do not contain sufficient supporting evidence to answer this specific question. " +
        "Please verify your query or upload a document containing the requested information.";

    public const string DefaultAmbiguousMessage =
        "The retrieved documents contain only partial or ambiguous information for this question. " +
        "Please clarify your question or provide a more specific source document.";

    private static readonly HashSet<string> StopWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "a", "an", "the", "and", "or", "but", "if", "in", "on", "at", "to", "for", "of", "with", "by",
        "from", "as", "is", "are", "was", "were", "be", "been", "being", "have", "has", "had", "do",
        "does", "did", "will", "would", "could", "should", "may", "might", "can", "must", "shall",
        "what", "which", "who", "whom", "whose", "when", "where", "why", "how", "this", "that",
        "these", "those", "it", "its", "they", "them", "their", "i", "me", "my", "you", "your", "we",
        "our", "about", "into", "over", "after", "before", "between", "within", "during", "under",
        "according", "knowledge", "base", "document", "documents", "doc", "guide", "overview", "file",
        "based", "provided", "mentioned", "listed", "recommended", "recommend", "recommends",
        "policy", "playbook", "baseline", "note", "notes", "please", "tell", "give", "find",
        "exact", "many", "much", "often", "used", "use", "using", "need", "needs", "following",
        "difference", "name", "two", "three", "example", "examples", "also", "very", "most", "least",
        "type", "types", "kind", "kinds", "specific", "related", "general", "question", "answer",
        "there", "here", "any", "some", "all", "each", "both", "more", "than", "then", "not", "no"
    };

    // High-signal synonym pairs for lightweight non-brittle term matching.
    private static readonly Dictionary<string, string[]> Synonyms = new(StringComparer.OrdinalIgnoreCase)
    {
        ["temperature"] = new[] { "temp", "oven", "preheat", "degree", "celsius", "fahrenheit" },
        ["timeframe"] = new[] { "time", "day", "days", "minute", "minutes", "hour", "hours", "week", "month", "year", "within", "quarter" },
        ["review"] = new[] { "lessons", "learned", "post-incident", "postmortem", "retrospective" },
        ["prevent"] = new[] { "preventing", "prevention", "mitigate", "mitigation", "defend", "defense", "protect" },
        ["harden"] = new[] { "hardened", "hardening", "restrict", "secure", "disable" },
        ["notify"] = new[] { "notified", "notification", "escalate", "escalation", "alert" },
        ["retain"] = new[] { "retained", "retention", "keep", "store", "storage" },
        ["volatile"] = new[] { "volatility" },
        ["technique"] = new[] { "techniques", "method", "methods", "action", "actions" },
        ["tactic"] = new[] { "tactics", "goal", "goals", "why" },
        ["cookie"] = new[] { "cookies", "httponly", "samesite", "secure" },
        ["firewall"] = new[] { "firewalls", "default-deny", "inbound", "egress", "port", "ports" },
        ["encryption"] = new[] { "encrypt", "encrypted", "tls", "cryptographic", "hash", "hashing" },
        ["log"] = new[] { "logs", "logging", "audit", "auditd", "auditing", "event", "telemetry" },
        ["backup"] = new[] { "backups", "restore", "recovery" },
        ["admin"] = new[] { "administrative", "administrator", "root", "sudo", "privilege", "privileges" },
        ["event"] = new[] { "events", "eventid" }
    };

    private static readonly Regex TokenRegex = new(@"[a-z0-9][a-z0-9-]*", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex QuantityUnitRegex = new(
        @"\b(\d+(?:\.\d+)?)\s*(days?|minutes?|mins?|hours?|hrs?|weeks?|months?|years?|c|f|km|bytes?|%|mb|gb)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex TimeCueRegex = new(
        @"\b(\d+\s*(?:(?:business|working|calendar)\s+)?(?:days?|minutes?|mins?|hours?|hrs?|weeks?|months?|years?|seconds?)|daily|weekly|monthly|quarterly|annual(?:ly)?|every\s+(?:day|week|month|quarter|year)|utc|\d{4})\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex NumericCueRegex = new(@"\b\d+(?:\.\d+)?\b", RegexOptions.Compiled);
    private static readonly Regex RoleCueRegex = new(
        @"\b(lead|team|soc|admin|administrator|officer|handler|manager|engineer|analyst|owner|notify|escalat\w*|responsible|root|sudo|user)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex ProcessCueRegex = new(
        @"(^\s*(?:\d+\.|[-*])\s+|\b(first|second|third|then|step|phase|order|lifecycle|must|should|apply|use|restrict|enforce|collect|configure|verify|isolate|remove|restore|maintain|conduct|prepare|validate|monitor|disable|enable)\b)",
        RegexOptions.IgnoreCase | RegexOptions.Multiline | RegexOptions.Compiled);
    private static readonly Regex DefinitionCueRegex = new(
        @"\b(is|are|represent\w*|provide\w*|refer\w*|mean\w*|used\s+to|define\w*|describes?|protects?|adds?)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>
    /// Evaluates whether the retrieved citations provide sufficient, unambiguous,
    /// non-conflicting evidence to answer <paramref name="question"/>.
    /// </summary>
    /// <param name="question">Current user question (or combined contextual query for eligible follow-ups).</param>
    /// <param name="citations">Retrieved candidate citations (already filtered by Stage 1 minRelevance).</param>
    /// <param name="minRelevance">Stage 1 minimum relevance threshold.</param>
    /// <param name="isContextualFollowUp">True when invoked via contextual re-retrieval on a multi-turn follow-up.</param>
    public static EvidenceSufficiencyResult Evaluate(
        string question,
        IEnumerable<CitationSource>? citations,
        float minRelevance,
        bool isContextualFollowUp = false)
    {
        // When contextual re-retrieval supplies a multi-line "{priorQuery}\n{followUp}", evaluate
        // coverage on the follow-up line first so terms from an earlier chunk of the same doc
        // do not dilute the specific follow-up's score.
        string effectiveQuestion = question;
        if (isContextualFollowUp && !string.IsNullOrEmpty(question) && question.Contains('\n', StringComparison.Ordinal))
        {
            string[] parts = question.Split('\n', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2)
            {
                string followUp = parts[^1].Trim();
                if (ExtractDistinctiveTerms(followUp).Count >= 1)
                {
                    effectiveQuestion = followUp;
                }
            }
        }

        QuestionType questionType = DetectQuestionType(effectiveQuestion);
        var qualifying = (citations ?? Enumerable.Empty<CitationSource>())
            .Where(c => c is not null &&
                        (!string.IsNullOrWhiteSpace(c.SourceName) || !string.IsNullOrWhiteSpace(c.Link)) &&
                        c.RelevanceScore >= minRelevance)
            .OrderByDescending(c => c.RelevanceScore)
            .ToList();

        if (qualifying.Count == 0)
        {
            return new EvidenceSufficiencyResult(
                EvidenceSufficiencyStatus.Insufficient,
                questionType,
                Array.Empty<CitationSource>(),
                "No retrieved citations met the Stage 1 relevance threshold.",
                DefaultInsufficientMessage);
        }

        // Check for cross-document numeric/timeframe contradictions before authorizing an answer.
        var conflict = DetectConflict(question, qualifying);
        if (conflict is not null)
        {
            return new EvidenceSufficiencyResult(
                EvidenceSufficiencyStatus.Conflicting,
                questionType,
                conflict.ConflictingSources,
                conflict.Reason,
                conflict.UserFacingMessage);
        }

        var queryTerms = ExtractDistinctiveTerms(effectiveQuestion);
        if (queryTerms.Count == 0)
        {
            return isContextualFollowUp
                ? new EvidenceSufficiencyResult(
                    EvidenceSufficiencyStatus.Sufficient,
                    questionType,
                    qualifying,
                    "Contextual follow-up supported by qualifying prior-turn retrieval.")
                : new EvidenceSufficiencyResult(
                    EvidenceSufficiencyStatus.Ambiguous,
                    questionType,
                    Array.Empty<CitationSource>(),
                    "Question contained no distinctive subject terms to verify against evidence.",
                    DefaultAmbiguousMessage);
        }

        var supportedDocs = new List<(CitationSource Citation, int MatchedCount, double Coverage, bool HasTypeCue)>();
        double bestCoverage = 0.0;

        foreach (CitationSource doc in qualifying)
        {
            string snippet = doc.Snippet ?? string.Empty;
            if (string.IsNullOrWhiteSpace(snippet))
            {
                continue;
            }

            var docTerms = ExtractAllNormalizedTerms(snippet);
            int matched = queryTerms.Count(qt => TermMatchesDocument(qt, docTerms, snippet));
            double coverage = (double)matched / queryTerms.Count;
            bool hasTypeCue = HasExpectedAnswerTypeCue(questionType, snippet);

            if (coverage > bestCoverage)
            {
                bestCoverage = coverage;
            }

            supportedDocs.Add((doc, matched, coverage, hasTypeCue));
        }

        // Require strong subject coverage AND answer-type support.
        // For NumericOrMeasurement / TimeframeOrDate / RoleOrOwner questions, require higher coverage
        // so sharing only generic domain words (e.g., "oven" / "temperature") cannot pass when the
        // actual subject (e.g., "chocolate", "souffle") is completely absent.
        double requiredCoverage = questionType switch
        {
            QuestionType.NumericOrMeasurement => 0.70,
            QuestionType.TimeframeOrDate => 0.50,
            QuestionType.RoleOrOwner => 0.50,
            _ => queryTerms.Count <= 2 ? 0.50 : 0.45
        };

        var sufficientDocs = supportedDocs
            .Where(d => d.MatchedCount >= 1 && d.Coverage >= requiredCoverage && d.HasTypeCue)
            .Select(d => d.Citation)
            .ToList();

        if (sufficientDocs.Count > 0)
        {
            return new EvidenceSufficiencyResult(
                EvidenceSufficiencyStatus.Sufficient,
                questionType,
                sufficientDocs,
                $"Sufficient evidence found in {sufficientDocs.Count} document(s) (best coverage={bestCoverage:F2}, type={questionType}).");
        }

        bool hasPartialMatch = supportedDocs.Any(d => d.MatchedCount >= 1 && d.Coverage >= 0.30);
        if (hasPartialMatch)
        {
            // Distinguish complete subject mismatch (e.g. banana bread vs chocolate souffle)
            // from genuinely incomplete/ambiguous coverage.
            var bestDoc = supportedDocs.OrderByDescending(d => d.Coverage).First();
            if (!bestDoc.HasTypeCue || bestDoc.Coverage >= 0.45)
            {
                return new EvidenceSufficiencyResult(
                    EvidenceSufficiencyStatus.Ambiguous,
                    questionType,
                    Array.Empty<CitationSource>(),
                    $"Partial match (best coverage={bestCoverage:F2}, hasTypeCue={bestDoc.HasTypeCue}) is insufficient for a grounded {questionType} answer.",
                    DefaultAmbiguousMessage);
            }
        }

        return new EvidenceSufficiencyResult(
            EvidenceSufficiencyStatus.Insufficient,
            questionType,
            Array.Empty<CitationSource>(),
            $"Retrieved document(s) did not cover the requested subject (best coverage={bestCoverage:F2}, queryTerms=[{string.Join(", ", queryTerms)}]).",
            DefaultInsufficientMessage);
    }

    public static QuestionType DetectQuestionType(string question)
    {
        if (string.IsNullOrWhiteSpace(question))
        {
            return QuestionType.GeneralFact;
        }

        string q = question.ToLowerInvariant();
        if (q.Contains("how many days", StringComparison.Ordinal) ||
            q.Contains("how many minutes", StringComparison.Ordinal) ||
            q.Contains("how many hours", StringComparison.Ordinal) ||
            q.Contains("how long", StringComparison.Ordinal) ||
            q.Contains("how often", StringComparison.Ordinal) ||
            q.Contains("timeframe", StringComparison.Ordinal) ||
            q.Contains("within", StringComparison.Ordinal) ||
            q.Contains("when ", StringComparison.Ordinal) ||
            q.Contains("deadline", StringComparison.Ordinal))
        {
            return QuestionType.TimeframeOrDate;
        }

        if (q.Contains("temperature", StringComparison.Ordinal) ||
            q.Contains("what port", StringComparison.Ordinal) ||
            q.Contains("distance", StringComparison.Ordinal) ||
            q.Contains("event id", StringComparison.Ordinal) ||
            q.Contains("score", StringComparison.Ordinal) ||
            q.Contains("version", StringComparison.Ordinal) ||
            q.Contains("how much", StringComparison.Ordinal))
        {
            return QuestionType.NumericOrMeasurement;
        }

        if (q.Contains("who ", StringComparison.Ordinal) ||
            q.Contains("who must", StringComparison.Ordinal) ||
            q.Contains("responsible", StringComparison.Ordinal) ||
            q.Contains("owner", StringComparison.Ordinal) ||
            q.Contains("which team", StringComparison.Ordinal))
        {
            return QuestionType.RoleOrOwner;
        }

        if (q.Contains("how should", StringComparison.Ordinal) ||
            q.Contains("how does", StringComparison.Ordinal) ||
            q.Contains("how do", StringComparison.Ordinal) ||
            q.Contains("order of", StringComparison.Ordinal) ||
            q.Contains("steps", StringComparison.Ordinal) ||
            q.Contains("phases", StringComparison.Ordinal) ||
            q.Contains("process", StringComparison.Ordinal) ||
            q.Contains("lifecycle", StringComparison.Ordinal))
        {
            return QuestionType.ProcessOrSequence;
        }

        if (q.Contains("what is the difference", StringComparison.Ordinal) ||
            q.Contains("difference between", StringComparison.Ordinal) ||
            q.Contains("what is ", StringComparison.Ordinal) ||
            q.Contains("define ", StringComparison.Ordinal))
        {
            return QuestionType.Definition;
        }

        return QuestionType.GeneralFact;
    }

    private static bool HasExpectedAnswerTypeCue(QuestionType questionType, string snippet)
    {
        return questionType switch
        {
            QuestionType.TimeframeOrDate => TimeCueRegex.IsMatch(snippet),
            QuestionType.NumericOrMeasurement => NumericCueRegex.IsMatch(snippet),
            QuestionType.RoleOrOwner => RoleCueRegex.IsMatch(snippet),
            QuestionType.ProcessOrSequence => ProcessCueRegex.IsMatch(snippet),
            QuestionType.Definition => DefinitionCueRegex.IsMatch(snippet),
            _ => true
        };
    }

    private static ConflictInfo? DetectConflict(string question, IReadOnlyList<CitationSource> docs)
    {
        if (docs.Count < 2)
        {
            return null;
        }

        var queryTerms = ExtractDistinctiveTerms(question);
        var perDocQuantities = new List<(CitationSource Doc, Dictionary<string, HashSet<string>> UnitValues, HashSet<string> Terms)>();

        foreach (CitationSource doc in docs)
        {
            if (string.IsNullOrWhiteSpace(doc.Snippet))
            {
                continue;
            }

            var unitValues = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (Match match in QuantityUnitRegex.Matches(doc.Snippet))
            {
                string value = match.Groups[1].Value;
                string unit = NormalizeUnit(match.Groups[2].Value);
                if (!unitValues.TryGetValue(unit, out var set))
                {
                    set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    unitValues[unit] = set;
                }
                set.Add(value);
            }

            var terms = ExtractAllNormalizedTerms(doc.Snippet);
            if (unitValues.Count > 0)
            {
                perDocQuantities.Add((doc, unitValues, terms));
            }
        }

        for (int i = 0; i < perDocQuantities.Count; i++)
        {
            for (int j = i + 1; j < perDocQuantities.Count; j++)
            {
                var a = perDocQuantities[i];
                var b = perDocQuantities[j];

                if (string.Equals(a.Doc.SourceName, b.Doc.SourceName, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                // Require shared query-relevant topic overlap so unrelated docs with different numbers
                // (e.g., "15 minutes" vs "5 days" on totally different topics) are NOT flagged as conflicting.
                var sharedQueryTerms = queryTerms.Where(qt =>
                    TermMatchesDocument(qt, a.Terms, a.Doc.Snippet) &&
                    TermMatchesDocument(qt, b.Terms, b.Doc.Snippet)).ToList();

                if (sharedQueryTerms.Count < 1)
                {
                    continue;
                }

                foreach (var kvp in a.UnitValues)
                {
                    string unit = kvp.Key;
                    if (!b.UnitValues.TryGetValue(unit, out var bValues))
                    {
                        continue;
                    }

                    // Only flag conflict if both docs report a single distinct incompatible value for the same unit.
                    if (kvp.Value.Count == 1 && bValues.Count == 1)
                    {
                        string valA = kvp.Value.First();
                        string valB = bValues.First();
                        if (!string.Equals(valA, valB, StringComparison.OrdinalIgnoreCase))
                        {
                            string docAName = string.IsNullOrWhiteSpace(a.Doc.SourceName) ? a.Doc.Link : a.Doc.SourceName;
                            string docBName = string.IsNullOrWhiteSpace(b.Doc.SourceName) ? b.Doc.Link : b.Doc.SourceName;
                            string message =
                                $"Conflicting evidence was found across retrieved sources for this question: " +
                                $"`{docAName}` states {valA} {unit}, while `{docBName}` states {valB} {unit}. " +
                                $"Please verify which source is authoritative.";
                            return new ConflictInfo(
                                new[] { a.Doc, b.Doc },
                                $"Conflicting values for unit '{unit}' between {docAName} ({valA}) and {docBName} ({valB}).",
                                message);
                        }
                    }
                }
            }
        }

        return null;
    }

    private static string NormalizeUnit(string rawUnit)
    {
        return rawUnit.ToLowerInvariant() switch
        {
            "day" or "days" => "days",
            "minute" or "minutes" or "min" or "mins" => "minutes",
            "hour" or "hours" or "hr" or "hrs" => "hours",
            "week" or "weeks" => "weeks",
            "month" or "months" => "months",
            "year" or "years" => "years",
            "byte" or "bytes" => "bytes",
            _ => rawUnit.ToLowerInvariant()
        };
    }

    private static List<string> ExtractDistinctiveTerms(string text)
    {
        string normalized = RemoveDiacritics(text ?? string.Empty).ToLowerInvariant();
        return TokenRegex.Matches(normalized)
            .Select(m => m.Value)
            .Where(t => t.Length >= 2 && !StopWords.Contains(t))
            .Select(Stem)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static HashSet<string> ExtractAllNormalizedTerms(string text)
    {
        string normalized = RemoveDiacritics(text ?? string.Empty).ToLowerInvariant();
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match match in TokenRegex.Matches(normalized))
        {
            set.Add(match.Value);
            set.Add(Stem(match.Value));
        }

        return set;
    }

    private static bool TermMatchesDocument(string queryTerm, HashSet<string> docTerms, string rawSnippet)
    {
        if (docTerms.Contains(queryTerm))
        {
            return true;
        }

        string lowerSnippet = RemoveDiacritics(rawSnippet).ToLowerInvariant();
        if (queryTerm.Length >= 4 && lowerSnippet.Contains(queryTerm, StringComparison.Ordinal))
        {
            return true;
        }

        foreach (var kvp in Synonyms)
        {
            string keyStem = Stem(kvp.Key);
            if (string.Equals(queryTerm, keyStem, StringComparison.OrdinalIgnoreCase) ||
                kvp.Value.Any(s => string.Equals(queryTerm, Stem(s), StringComparison.OrdinalIgnoreCase)))
            {
                if (docTerms.Contains(keyStem) || kvp.Value.Any(s => docTerms.Contains(Stem(s))))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static string Stem(string token)
    {
        if (token.Length > 5 && token.EndsWith("ing", StringComparison.Ordinal))
        {
            return token.Substring(0, token.Length - 3);
        }

        if (token.Length > 4 && token.EndsWith("ed", StringComparison.Ordinal))
        {
            return token.Substring(0, token.Length - 2);
        }

        if (token.Length > 4 && token.EndsWith("es", StringComparison.Ordinal))
        {
            return token.Substring(0, token.Length - 2);
        }

        if (token.Length > 3 && token.EndsWith("s", StringComparison.Ordinal) && !token.EndsWith("ss", StringComparison.Ordinal))
        {
            return token.Substring(0, token.Length - 1);
        }

        return token;
    }

    private static string RemoveDiacritics(string value)
    {
        string formD = value.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(formD.Length);
        foreach (char c in formD)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                sb.Append(c);
            }
        }

        return sb.ToString().Normalize(NormalizationForm.FormC);
    }

    private sealed record ConflictInfo(
        IReadOnlyList<CitationSource> ConflictingSources,
        string Reason,
        string UserFacingMessage);
}
