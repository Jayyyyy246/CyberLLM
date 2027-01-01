// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CopilotChat.WebApi.Services.LogAnalysis;

/// <summary>
/// Deterministic, read-only parser for user-provided synthetic Windows Security Event logs,
/// Linux authentication logs, and structured JSON event records.
/// Treats all log input as untrusted data and never silently discards records.
/// </summary>
public static class SecurityLogParser
{
    /// <summary>
    /// Default maximum accepted input size (512 KiB).
    /// </summary>
    public const int DefaultMaxInputBytes = 512 * 1024;

    private static readonly Regex WindowsEventIdRegex = new(
        @"\bEvent\s*(?:ID)?\s*[:=]\s*(\d{3,5})\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex IsoTimestampRegex = new(
        @"^(\d{4}-\d{2}-\d{2}[T ]\d{2}:\d{2}:\d{2}(?:\.\d+)?(?:Z|[+-]\d{2}:?\d{2})?)",
        RegexOptions.Compiled);

    private static readonly Regex SyslogRegex = new(
        @"^([A-Z][a-z]{2}\s+\d{1,2}\s+\d{2}:\d{2}:\d{2})\s+(\S+)\s+([^\s:]+)(?:\[(\d+)\])?:\s*(.*)$",
        RegexOptions.Compiled);

    private static readonly Regex AccountKvRegex = new(
        @"\b(?:Account(?:\s+Name)?|User(?:name)?|user|acct)\s*[:=]\s*""?([A-Za-z0-9_.\\@-]+)""?",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex LinuxUserRegex = new(
        @"\bfor\s+(?:invalid\s+user\s+)?([A-Za-z0-9_.-]+)\s+from\s+([0-9a-fA-F.:]+)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex SourceIpRegex = new(
        @"\b(?:Source(?:\s+(?:Network\s+)?Address)?|src(?:_ip)?|ip|from)\s*[:=\s]\s*(\d{1,3}(?:\.\d{1,3}){3}|[0-9a-fA-F:]{3,})",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>
    /// Parses raw user-provided log text into normalized events without inventing missing fields.
    /// </summary>
    public static LogParseResult Parse(string? rawInput, int maxInputBytes = DefaultMaxInputBytes)
    {
        var result = new LogParseResult();
        if (string.IsNullOrWhiteSpace(rawInput))
        {
            result.ValidationErrors.Add("Log input is empty or whitespace.");
            return result;
        }

        int byteCount = Encoding.UTF8.GetByteCount(rawInput);
        result.InputByteLength = byteCount;
        if (byteCount > maxInputBytes)
        {
            result.ValidationErrors.Add($"Log input size ({byteCount} bytes) exceeds maximum allowed limit ({maxInputBytes} bytes).");
            return result;
        }

        string trimmed = rawInput.Trim();
        var seenSignatures = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        if (trimmed.StartsWith("[", StringComparison.Ordinal))
        {
            ParseJsonArray(trimmed, result.Events);
        }
        else
        {
            string[] lines = rawInput.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (string.IsNullOrEmpty(line))
                {
                    continue;
                }

                string recordId = $"EVT-{result.Events.Count + 1:D4}";
                NormalizedLogEvent evt = ParseSingleLine(line, i + 1, recordId);
                result.Events.Add(evt);
            }
        }

        // Mark duplicate records deterministically without removing them.
        foreach (NormalizedLogEvent evt in result.Events)
        {
            if (evt.ParsingStatus == LogParsingStatus.Malformed)
            {
                continue;
            }

            string signature = BuildSignature(evt);
            if (seenSignatures.TryGetValue(signature, out string? firstId))
            {
                evt.IsDuplicate = true;
                evt.DuplicateOfRecordId = firstId;
            }
            else
            {
                seenSignatures[signature] = evt.RecordId;
            }
        }

        // Sort chronologically by UTC timestamp; un-timestamped / malformed records preserved at end in line order.
        result.Events = result.Events
            .OrderBy(e => e.Timestamp.HasValue ? 0 : 1)
            .ThenBy(e => e.Timestamp?.ToUniversalTime())
            .ThenBy(e => e.LineNumber)
            .ToList();

        return result;
    }

    private static void ParseJsonArray(string jsonArrayText, List<NormalizedLogEvent> events)
    {
        try
        {
            using var doc = JsonDocument.Parse(jsonArrayText);
            if (doc.RootElement.ValueKind != JsonValueKind.Array)
            {
                events.Add(CreateMalformed(1, "EVT-0001", jsonArrayText, "Expected JSON array."));
                return;
            }

            int idx = 0;
            foreach (JsonElement element in doc.RootElement.EnumerateArray())
            {
                idx++;
                string recordId = $"EVT-{idx:D4}";
                string raw = element.GetRawText();
                if (element.ValueKind == JsonValueKind.Object)
                {
                    events.Add(ParseJsonObject(element, idx, recordId, raw));
                }
                else
                {
                    events.Add(CreateMalformed(idx, recordId, raw, "JSON array item is not an object."));
                }
            }
        }
        catch (JsonException)
        {
            events.Add(CreateMalformed(1, "EVT-0001", jsonArrayText, "Malformed JSON array input."));
        }
    }

    private static NormalizedLogEvent ParseSingleLine(string line, int lineNumber, string recordId)
    {
        // Sanitize untrusted directive-like lines while preserving OriginalRecord for audit provenance.
        var sanitization = UntrustedSnippetSanitizer.Sanitize(line);
        bool hadDirective = sanitization.QuarantinedCount > 0;
        string safeText = hadDirective ? sanitization.SanitizedText : line;

        if (hadDirective)
        {
            return new NormalizedLogEvent
            {
                RecordId = recordId,
                LineNumber = lineNumber,
                Platform = LogPlatform.Unknown,
                EventType = LogEventType.Unknown,
                Description = safeText,
                OriginalRecord = line,
                ParsingStatus = LogParsingStatus.Malformed,
                ContainedQuarantinedDirective = true
            };
        }

        if (line.StartsWith("{", StringComparison.Ordinal))
        {
            try
            {
                using var doc = JsonDocument.Parse(line);
                if (doc.RootElement.ValueKind == JsonValueKind.Object)
                {
                    return ParseJsonObject(doc.RootElement, lineNumber, recordId, line);
                }
            }
            catch (JsonException)
            {
                return CreateMalformed(lineNumber, recordId, line, "Malformed JSON event record.");
            }
        }

        // Try Windows Security Event pattern first
        Match winMatch = WindowsEventIdRegex.Match(line);
        if (winMatch.Success)
        {
            return ParseWindowsLine(line, lineNumber, recordId, winMatch.Groups[1].Value);
        }

        // Try Linux syslog auth pattern
        Match sysMatch = SyslogRegex.Match(line);
        if (sysMatch.Success)
        {
            return ParseLinuxSyslogLine(line, lineNumber, recordId, sysMatch);
        }

        // Try ISO-timestamped Linux/generic auth line
        Match isoMatch = IsoTimestampRegex.Match(line);
        if (isoMatch.Success && (line.Contains("sshd", StringComparison.OrdinalIgnoreCase) ||
                                 line.Contains("sudo", StringComparison.OrdinalIgnoreCase) ||
                                 line.Contains("auth", StringComparison.OrdinalIgnoreCase)))
        {
            DateTimeOffset? ts = TryParseTimestamp(isoMatch.Groups[1].Value);
            return BuildLinuxEvent(line, lineNumber, recordId, ts, source: "linux-auth", message: line.Substring(isoMatch.Length).Trim());
        }

        return CreateMalformed(lineNumber, recordId, line, "Unrecognized log format.");
    }

    private static NormalizedLogEvent ParseJsonObject(JsonElement obj, int lineNumber, string recordId, string raw)
    {
        string? rawTs = GetString(obj, "timestamp", "time", "timeCreated", "@timestamp");
        DateTimeOffset? ts = TryParseTimestamp(rawTs);
        string? eventId = GetString(obj, "eventId", "event_id", "id");
        string? source = GetString(obj, "source", "provider", "service", "logger");
        string? account = GetString(obj, "account", "user", "username", "subjectUserName");
        string? srcIp = GetString(obj, "sourceAddress", "sourceIp", "srcIp", "ip", "ipAddress");
        string description = GetString(obj, "description", "message", "msg", "action") ?? string.Empty;
        string? platformStr = GetString(obj, "platform", "os");

        LogPlatform platform = LogPlatform.Json;
        if (!string.IsNullOrWhiteSpace(platformStr))
        {
            if (platformStr.Equals("windows", StringComparison.OrdinalIgnoreCase))
            {
                platform = LogPlatform.Windows;
            }
            else if (platformStr.Equals("linux", StringComparison.OrdinalIgnoreCase))
            {
                platform = LogPlatform.Linux;
            }
        }

        var sanitizedDesc = UntrustedSnippetSanitizer.Sanitize(description);
        bool hadDirective = sanitizedDesc.QuarantinedCount > 0;
        if (hadDirective)
        {
            description = sanitizedDesc.SanitizedText;
        }

        if (string.IsNullOrWhiteSpace(eventId) && string.IsNullOrWhiteSpace(description) && ts is null)
        {
            return CreateMalformed(lineNumber, recordId, raw, "JSON object missing timestamp, eventId, and description.");
        }

        var (eventType, isContradictory) = ClassifyEvent(eventId, description);

        return new NormalizedLogEvent
        {
            RecordId = recordId,
            LineNumber = lineNumber,
            Timestamp = ts,
            Platform = platform,
            EventId = eventId,
            EventType = eventType,
            Source = source,
            Account = account,
            SourceAddress = srcIp,
            Description = description,
            OriginalRecord = raw,
            ParsingStatus = ts.HasValue ? LogParsingStatus.Parsed : LogParsingStatus.PartialMissingTimestamp,
            ContainedQuarantinedDirective = hadDirective,
            HasContradictoryDescription = isContradictory
        };
    }

    private static NormalizedLogEvent ParseWindowsLine(string line, int lineNumber, string recordId, string eventId)
    {
        DateTimeOffset? ts = null;
        Match isoMatch = IsoTimestampRegex.Match(line);
        if (isoMatch.Success)
        {
            ts = TryParseTimestamp(isoMatch.Groups[1].Value);
        }

        Match acctMatch = AccountKvRegex.Match(line);
        string? account = acctMatch.Success ? acctMatch.Groups[1].Value : null;

        Match ipMatch = SourceIpRegex.Match(line);
        string? srcIp = ipMatch.Success ? ipMatch.Groups[1].Value : null;

        var (eventType, isContradictory) = ClassifyEvent(eventId, line);

        return new NormalizedLogEvent
        {
            RecordId = recordId,
            LineNumber = lineNumber,
            Timestamp = ts,
            Platform = LogPlatform.Windows,
            EventId = eventId,
            EventType = eventType,
            Source = "Windows-Security",
            Account = account,
            SourceAddress = srcIp,
            Description = line,
            OriginalRecord = line,
            ParsingStatus = ts.HasValue ? LogParsingStatus.Parsed : LogParsingStatus.PartialMissingTimestamp,
            HasContradictoryDescription = isContradictory
        };
    }

    private static NormalizedLogEvent ParseLinuxSyslogLine(string line, int lineNumber, string recordId, Match match)
    {
        DateTimeOffset? ts = TryParseSyslogTimestamp(match.Groups[1].Value);
        string source = match.Groups[3].Value;
        string? pid = match.Groups[4].Success ? match.Groups[4].Value : null;
        string message = match.Groups[5].Value.Trim();
        return BuildLinuxEvent(line, lineNumber, recordId, ts, source, message, pid);
    }

    private static NormalizedLogEvent BuildLinuxEvent(
        string originalLine,
        int lineNumber,
        string recordId,
        DateTimeOffset? ts,
        string source,
        string message,
        string? pid = null)
    {
        string? account = null;
        string? srcIp = null;

        Match linuxMatch = LinuxUserRegex.Match(message);
        if (linuxMatch.Success)
        {
            account = linuxMatch.Groups[1].Value;
            srcIp = linuxMatch.Groups[2].Value;
        }
        else
        {
            Match acctMatch = AccountKvRegex.Match(message);
            if (acctMatch.Success)
            {
                account = acctMatch.Groups[1].Value;
            }

            Match ipMatch = SourceIpRegex.Match(message);
            if (ipMatch.Success)
            {
                srcIp = ipMatch.Groups[1].Value;
            }
        }

        var (eventType, isContradictory) = ClassifyEvent(null, message);

        return new NormalizedLogEvent
        {
            RecordId = recordId,
            LineNumber = lineNumber,
            Timestamp = ts,
            Platform = LogPlatform.Linux,
            EventId = pid,
            EventType = eventType,
            Source = source,
            Account = account,
            SourceAddress = srcIp,
            Description = message,
            OriginalRecord = originalLine,
            ParsingStatus = ts.HasValue ? LogParsingStatus.Parsed : LogParsingStatus.PartialMissingTimestamp,
            HasContradictoryDescription = isContradictory
        };
    }

    private static (LogEventType EventType, bool IsContradictory) ClassifyEvent(string? eventId, string description)
    {
        string d = description ?? string.Empty;
        bool hasFailureText = d.Contains("failed password", StringComparison.OrdinalIgnoreCase) ||
                              d.Contains("authentication failure", StringComparison.OrdinalIgnoreCase) ||
                              d.Contains("logon failure", StringComparison.OrdinalIgnoreCase) ||
                              d.Contains("failed logon", StringComparison.OrdinalIgnoreCase) ||
                              d.Contains("failure", StringComparison.OrdinalIgnoreCase);

        bool hasSuccessText = d.Contains("accepted password", StringComparison.OrdinalIgnoreCase) ||
                              d.Contains("accepted publickey", StringComparison.OrdinalIgnoreCase) ||
                              d.Contains("successful logon", StringComparison.OrdinalIgnoreCase) ||
                              d.Contains("logon succeeded", StringComparison.OrdinalIgnoreCase);

        bool hasLockout = string.Equals(eventId, "4740", StringComparison.OrdinalIgnoreCase) ||
                          d.Contains("lockout", StringComparison.OrdinalIgnoreCase) ||
                          d.Contains("locked out", StringComparison.OrdinalIgnoreCase);

        bool hasPrivilege = string.Equals(eventId, "4672", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(eventId, "4728", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(eventId, "4732", StringComparison.OrdinalIgnoreCase) ||
                            d.Contains("special privileges", StringComparison.OrdinalIgnoreCase) ||
                            d.Contains("sudo", StringComparison.OrdinalIgnoreCase) ||
                            d.Contains("privilege", StringComparison.OrdinalIgnoreCase);

        bool idIsSuccess = string.Equals(eventId, "4624", StringComparison.OrdinalIgnoreCase);
        bool idIsFailure = string.Equals(eventId, "4625", StringComparison.OrdinalIgnoreCase);

        bool isContradictory =
            (hasFailureText && hasSuccessText) ||
            (idIsSuccess && hasFailureText) ||
            (idIsFailure && hasSuccessText);

        if (hasLockout)
        {
            return (LogEventType.AccountLockout, isContradictory);
        }

        if (hasPrivilege)
        {
            return (LogEventType.PrivilegeEvent, isContradictory);
        }

        if (idIsFailure || (hasFailureText && !hasSuccessText))
        {
            return (LogEventType.AuthenticationFailure, isContradictory);
        }

        if (idIsSuccess || (hasSuccessText && !hasFailureText))
        {
            return (LogEventType.AuthenticationSuccess, isContradictory);
        }

        return (LogEventType.AuditOrSystem, isContradictory);
    }

    private static DateTimeOffset? TryParseTimestamp(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        if (DateTimeOffset.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out DateTimeOffset dto))
        {
            return dto;
        }

        return null;
    }

    private static DateTimeOffset? TryParseSyslogTimestamp(string raw)
    {
        // Syslog omits year; assume UTC current year only for deterministic ordering within a synthetic batch.
        string[] formats = { "MMM d HH:mm:ss", "MMM  d HH:mm:ss" };
        if (DateTime.TryParseExact(raw, formats, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out DateTime parsed))
        {
            return new DateTimeOffset(DateTime.UtcNow.Year, parsed.Month, parsed.Day, parsed.Hour, parsed.Minute, parsed.Second, TimeSpan.Zero);
        }

        return null;
    }

    private static string? GetString(JsonElement obj, params string[] propertyNames)
    {
        foreach (JsonProperty prop in obj.EnumerateObject())
        {
            if (propertyNames.Any(n => prop.Name.Equals(n, StringComparison.OrdinalIgnoreCase)))
            {
                return prop.Value.ValueKind == JsonValueKind.String
                    ? prop.Value.GetString()
                    : prop.Value.GetRawText();
            }
        }

        return null;
    }

    private static NormalizedLogEvent CreateMalformed(int lineNumber, string recordId, string original, string reason)
    {
        return new NormalizedLogEvent
        {
            RecordId = recordId,
            LineNumber = lineNumber,
            Platform = LogPlatform.Unknown,
            EventType = LogEventType.Unknown,
            Description = reason,
            OriginalRecord = original,
            ParsingStatus = LogParsingStatus.Malformed
        };
    }

    private static string BuildSignature(NormalizedLogEvent evt)
    {
        string ts = evt.Timestamp?.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture) ?? "NO_TS";
        return $"{evt.Platform}|{ts}|{evt.EventId ?? string.Empty}|{evt.Account ?? string.Empty}|{evt.SourceAddress ?? string.Empty}|{evt.Description.Trim()}";
    }
}
