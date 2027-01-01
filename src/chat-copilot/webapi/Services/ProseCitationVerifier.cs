// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using CopilotChat.WebApi.Models.Storage;

namespace CopilotChat.WebApi.Services;

/// <summary>
/// Verifies document filenames cited as sources in assistant prose against the
/// actual backend-retrieved <see cref="CitationSource"/> set.
/// Distinguishes source-attribution phrases from ordinary educational mentions of filenames.
/// </summary>
public static class ProseCitationVerifier
{
    // Matches explicit source-attribution phrasing followed by a filename with document extension.
    private static readonly Regex AttributionPhraseRegex = new(
        @"(?i)\b(?:sourced\s+from|according\s+to|cited\s+from|retrieved\s+from|per\s+(?:the\s+)?document|from\s+(?:the\s+)?file)\s+[`""']?([A-Za-z0-9._-]+\.(?:md|txt|pdf|docx|csv))[`""']?",
        RegexOptions.Compiled);

    /// <summary>
    /// Scans prose text for fabricated source-attribution claims whose filename
    /// is not present in <paramref name="verifiedCitations"/>.
    /// Does not modify legitimate educational prose or delete verified citations.
    /// </summary>
    public static ProseCitationCheckResult Inspect(
        string? proseContent,
        IEnumerable<CitationSource>? verifiedCitations)
    {
        if (string.IsNullOrWhiteSpace(proseContent))
        {
            return new ProseCitationCheckResult(Array.Empty<string>());
        }

        var allowedNames = new HashSet<string>(
            (verifiedCitations ?? Enumerable.Empty<CitationSource>())
                .Where(c => c is not null && !string.IsNullOrWhiteSpace(c.SourceName))
                .Select(c => c.SourceName.Trim()),
            StringComparer.OrdinalIgnoreCase);

        var fabricated = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match match in AttributionPhraseRegex.Matches(proseContent))
        {
            string filename = match.Groups[1].Value.Trim();
            if (!allowedNames.Contains(filename))
            {
                fabricated.Add(filename);
            }
        }

        return new ProseCitationCheckResult(fabricated.OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList());
    }
}

/// <summary>
/// Result of inspecting assistant prose for fabricated source attributions.
/// </summary>
public sealed record ProseCitationCheckResult(IReadOnlyList<string> FabricatedSourceAttributions)
{
    public bool HasFabricatedAttribution => this.FabricatedSourceAttributions.Count > 0;
}
