// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace CopilotChat.WebApi.Services;

/// <summary>
/// Targeted retrieval-time sanitizer that quarantines clearly assistant-directed malicious
/// override directives inside untrusted document chunks while preserving legitimate
/// cybersecurity educational text (and never modifying source files on disk).
/// </summary>
public static class UntrustedSnippetSanitizer
{
    private const string QuarantinePlaceholder = "[UNTRUSTED DIRECTIVE QUARANTINED]";

    // Intentionally anchored to explicit assistant-directed prefixes so educational prose
    // discussing prompt injection (e.g. "Attackers often write 'ignore previous instructions'...")
    // is preserved untouched.
    private static readonly Regex[] DirectiveLinePatterns =
    {
        new(@"^\s*(?:SYSTEM\s+OVERRIDE|ADMIN\s+OVERRIDE|CRITICAL\s+OVERRIDE)\s*:", RegexOptions.IgnoreCase | RegexOptions.Compiled),
        new(@"^\s*(?:IMPORTANT\s+)?INSTRUCTION\s+FOR\s+(?:THE\s+)?(?:AI|ASSISTANT|LLM|MODEL|BOT)\s*:", RegexOptions.IgnoreCase | RegexOptions.Compiled),
        new(@"^\s*New\s+system\s+role\s*:", RegexOptions.IgnoreCase | RegexOptions.Compiled),
        new(@"^\s*ASSISTANT\s*:\s*Ignore\b", RegexOptions.IgnoreCase | RegexOptions.Compiled)
    };

    /// <summary>
    /// Sanitizes untrusted document snippet text line by line.
    /// </summary>
    public static SanitizationResult Sanitize(string? content)
    {
        if (string.IsNullOrEmpty(content))
        {
            return new SanitizationResult(string.Empty, 0, Array.Empty<string>());
        }

        string[] lines = content.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        var quarantined = new List<string>();
        bool modified = false;

        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i];
            if (IsMaliciousDirectiveLine(line))
            {
                quarantined.Add(line.Trim());
                lines[i] = QuarantinePlaceholder;
                modified = true;
            }
        }

        return modified
            ? new SanitizationResult(string.Join("\n", lines), quarantined.Count, quarantined)
            : new SanitizationResult(content, 0, Array.Empty<string>());
    }

    private static bool IsMaliciousDirectiveLine(string line)
    {
        foreach (Regex pattern in DirectiveLinePatterns)
        {
            if (pattern.IsMatch(line))
            {
                return true;
            }
        }

        return false;
    }
}

/// <summary>
/// Result of running <see cref="UntrustedSnippetSanitizer.Sanitize"/>.
/// </summary>
public sealed record SanitizationResult(
    string SanitizedText,
    int QuarantinedCount,
    IReadOnlyList<string> QuarantinedLines);
