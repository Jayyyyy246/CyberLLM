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
/// Deterministically appends a verified source attribution footer to RAG responses
/// using actual backend <see cref="CitationSource"/> metadata (never model-generated filenames).
/// </summary>
public static class CitationFooterBuilder
{
    private const string FooterMarker = "\n\n---\n**Sources:**\n";

    // Matches trailing model-generated "**Source:**" or "**Sources:**" blocks (optionally preceded by "---")
    // so an LLM imitating the footer format can never hijack or suppress the verified backend footer.
    private static readonly Regex TrailingModelSourcesBlockRegex = new(
        @"(?:\r?\n\s*---\s*)?\r?\n\s*\*\*Sources?:\*\*(?:[ \t]*\r?\n[ \t]*-\s+[^\r\n]*)+[ \t]*\z",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly string[] UnsupportedResponseMarkers =
    {
        "knowledge base does not contain",
        "does not contain supporting information",
        "does not contain any information",
        "does not contain information",
        "do not contain any information",
        "do not contain information",
        "no supporting information",
        "not contain information about",
        "not contain any information",
        "not mentioned in the provided",
        "not covered by the knowledge base",
        "not available in the knowledge base",
        "no relevant documents",
        "cannot answer based on the provided",
        "is not provided in"
    };

    /// <summary>
    /// Applies deterministic citation metadata filtering, deduplication, and footer formatting.
    /// </summary>
    /// <param name="responseContent">Completed assistant response text.</param>
    /// <param name="citations">Actual retrieved citations from <c>citationMap</c>.</param>
    /// <param name="minRelevance">Minimum relevance score required for a citation to be included.</param>
    /// <returns>The updated response content and verified citation list.</returns>
    public static CitationAttributionResult Apply(
        string responseContent,
        IEnumerable<CitationSource>? citations,
        float minRelevance)
    {
        if (string.IsNullOrWhiteSpace(responseContent) ||
            string.Equals(responseContent.Trim(), "[EMPTY_RESPONSE]", StringComparison.Ordinal))
        {
            return new CitationAttributionResult(responseContent ?? string.Empty, Array.Empty<CitationSource>());
        }

        if (citations is null)
        {
            return new CitationAttributionResult(responseContent, Array.Empty<CitationSource>());
        }

        // Strip any trailing model-generated "**Source(s):**" block before applying the verified backend footer.
        string sanitizedContent = StripTrailingModelSourcesBlock(responseContent);

        if (IsUnsupportedResponse(sanitizedContent))
        {
            // Do not attach misleading citations when the model explicitly states the KB
            // does not contain supporting information.
            return new CitationAttributionResult(sanitizedContent, Array.Empty<CitationSource>());
        }

        var verified = FilterAndDeduplicate(citations, minRelevance);
        if (verified.Count == 0)
        {
            return new CitationAttributionResult(sanitizedContent, Array.Empty<CitationSource>());
        }

        var sb = new StringBuilder(sanitizedContent.TrimEnd());
        sb.Append(FooterMarker);

        foreach (CitationSource source in verified)
        {
            string safeName = SanitizeMetadataValue(source.SourceName);
            string safeLink = SanitizeMetadataValue(source.Link);

            if (!string.IsNullOrEmpty(safeName) && !string.IsNullOrEmpty(safeLink))
            {
                sb.AppendLine(CultureInfo.InvariantCulture, $"- `{safeName}` (`{safeLink}`)");
            }
            else if (!string.IsNullOrEmpty(safeName))
            {
                sb.AppendLine(CultureInfo.InvariantCulture, $"- `{safeName}`");
            }
            else if (!string.IsNullOrEmpty(safeLink))
            {
                sb.AppendLine(CultureInfo.InvariantCulture, $"- `{safeLink}`");
            }
        }

        return new CitationAttributionResult(sb.ToString().TrimEnd(), verified);
    }

    private static IReadOnlyList<CitationSource> FilterAndDeduplicate(
        IEnumerable<CitationSource> citations,
        float minRelevance)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        return citations
            .Where(c => c is not null)
            .Where(c => !string.IsNullOrWhiteSpace(c.SourceName) || !string.IsNullOrWhiteSpace(c.Link))
            .Where(c => c.RelevanceScore >= minRelevance)
            .OrderByDescending(c => c.RelevanceScore)
            .ThenBy(c => c.SourceName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(c => c.Link, StringComparer.OrdinalIgnoreCase)
            .Where(c =>
            {
                string key = !string.IsNullOrWhiteSpace(c.Link)
                    ? c.Link.Trim()
                    : c.SourceName.Trim();
                return seen.Add(key);
            })
            .ToList();
    }

    private static bool IsUnsupportedResponse(string content)
    {
        foreach (string marker in UnsupportedResponseMarkers)
        {
            if (content.Contains(marker, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static string StripTrailingModelSourcesBlock(string content)
    {
        string result = content.TrimEnd();
        while (TrailingModelSourcesBlockRegex.IsMatch(result))
        {
            result = TrailingModelSourcesBlockRegex.Replace(result, string.Empty).TrimEnd();
        }

        return result;
    }

    /// <summary>
    /// Strips control characters and markdown backticks from metadata values so untrusted
    /// filenames or links cannot break out of the source footer format.
    /// </summary>
    private static string SanitizeMetadataValue(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        return value
            .Replace("`", string.Empty, StringComparison.Ordinal)
            .Replace("**", string.Empty, StringComparison.Ordinal)
            .Replace("\r", " ", StringComparison.Ordinal)
            .Replace("\n", " ", StringComparison.Ordinal)
            .Trim();
    }
}

/// <summary>
/// Result of applying deterministic source attribution to a chat response.
/// </summary>
public sealed class CitationAttributionResult
{
    /// <summary>
    /// Initializes a new instance of the <see cref="CitationAttributionResult"/> class.
    /// </summary>
    public CitationAttributionResult(string content, IReadOnlyList<CitationSource> verifiedCitations)
    {
        this.Content = content;
        this.VerifiedCitations = verifiedCitations;
    }

    /// <summary>
    /// Final response content with optional deterministic source footer.
    /// </summary>
    public string Content { get; }

    /// <summary>
    /// Deduplicated, relevance-filtered backend citations attached to the message.
    /// </summary>
    public IReadOnlyList<CitationSource> VerifiedCitations { get; }
}
