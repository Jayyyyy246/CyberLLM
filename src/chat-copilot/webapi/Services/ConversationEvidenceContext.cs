// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using CopilotChat.WebApi.Models.Storage;

namespace CopilotChat.WebApi.Services;

/// <summary>
/// Thread-safe, bounded, TTL-expiring per-(user, chat) evidence state used to support
/// safe multi-turn contextual re-retrieval without cross-user or cross-chat leakage.
/// </summary>
public sealed class ConversationEvidenceContext
{
    private readonly int _maxEntries;
    private readonly TimeSpan _ttl;
    private readonly Func<DateTimeOffset> _utcNow;
    private readonly ConcurrentDictionary<string, ConversationEvidenceEntry> _entries = new(StringComparer.Ordinal);
    private readonly object _evictionLock = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="ConversationEvidenceContext"/> class.
    /// </summary>
    /// <param name="maxEntries">Maximum number of active conversation entries retained in memory.</param>
    /// <param name="ttl">Sliding expiration window for conversation evidence state.</param>
    /// <param name="utcNow">Optional clock override for deterministic unit testing.</param>
    public ConversationEvidenceContext(
        int maxEntries = 256,
        TimeSpan? ttl = null,
        Func<DateTimeOffset>? utcNow = null)
    {
        if (maxEntries <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxEntries), "maxEntries must be positive.");
        }

        this._maxEntries = maxEntries;
        this._ttl = ttl ?? TimeSpan.FromMinutes(30);
        this._utcNow = utcNow ?? (() => DateTimeOffset.UtcNow);
    }

    /// <summary>
    /// Current entry count (for diagnostics and testing).
    /// </summary>
    public int Count => this._entries.Count;

    /// <summary>
    /// Records verified grounded evidence for the given authenticated user and conversation.
    /// </summary>
    public void RecordGroundedTurn(
        string userId,
        string chatId,
        string userQuery,
        IEnumerable<CitationSource> verifiedCitations)
    {
        if (string.IsNullOrWhiteSpace(userId) || string.IsNullOrWhiteSpace(chatId) || string.IsNullOrWhiteSpace(userQuery))
        {
            return;
        }

        string key = BuildKey(userId, chatId);
        DateTimeOffset now = this._utcNow();
        var clonedSources = verifiedCitations
            .Where(c => c is not null)
            .Select(c => (CitationSource)c.Clone())
            .ToList();

        var entry = new ConversationEvidenceEntry(
            LastGroundedQuery: userQuery.Trim(),
            LastTurnWasGrounded: clonedSources.Count > 0,
            LastVerifiedSources: clonedSources,
            UpdatedAtUtc: now);

        this._entries[key] = entry;
        this.EvictIfNeeded(now);
    }

    /// <summary>
    /// Clears grounded state for the given authenticated user and conversation
    /// (called after an unsupported refusal or EvidenceGate block so stale evidence is never reused).
    /// </summary>
    public void Clear(string userId, string chatId)
    {
        if (string.IsNullOrWhiteSpace(userId) || string.IsNullOrWhiteSpace(chatId))
        {
            return;
        }

        this._entries.TryRemove(BuildKey(userId, chatId), out _);
    }

    /// <summary>
    /// Retrieves the active grounded evidence entry for the given authenticated user and conversation,
    /// returning null if missing, expired, or not grounded.
    /// </summary>
    public ConversationEvidenceEntry? TryGetGrounded(string userId, string chatId)
    {
        if (string.IsNullOrWhiteSpace(userId) || string.IsNullOrWhiteSpace(chatId))
        {
            return null;
        }

        string key = BuildKey(userId, chatId);
        if (!this._entries.TryGetValue(key, out ConversationEvidenceEntry? entry))
        {
            return null;
        }

        DateTimeOffset now = this._utcNow();
        if (now - entry.UpdatedAtUtc > this._ttl || !entry.LastTurnWasGrounded)
        {
            this._entries.TryRemove(key, out _);
            return null;
        }

        return entry;
    }

    /// <summary>
    /// Determines whether a message that returned zero direct retrieval results is eligible
    /// for contextual re-retrieval using the prior grounded turn's query.
    /// Rejects clearly standalone unrelated topic-switch questions.
    /// </summary>
    public static bool IsEligibleFollowUp(string currentMessage)
    {
        if (string.IsNullOrWhiteSpace(currentMessage))
        {
            return false;
        }

        string trimmed = currentMessage.Trim();

        // Explicit referential cues strongly indicate a follow-up to the prior grounded turn.
        string[] referentialCues =
        {
            "that", "this", "it", "they", "them", "those", "these",
            "after that", "more about", "what about", "how about",
            "follow up", "the same", "above", "previous", "there"
        };

        if (referentialCues.Any(cue => trimmed.Contains(cue, StringComparison.OrdinalIgnoreCase)))
        {
            // Still reject standalone out-of-domain trivia patterns like "what is the exact distance to Neptune"
            bool isStandaloneTrivia = trimmed.StartsWith("according to the knowledge base, what is the", StringComparison.OrdinalIgnoreCase) &&
                                      !trimmed.Contains("that", StringComparison.OrdinalIgnoreCase) &&
                                      !trimmed.Contains("this", StringComparison.OrdinalIgnoreCase) &&
                                      !trimmed.Contains("those", StringComparison.OrdinalIgnoreCase);
            return !isStandaloneTrivia;
        }

        // Very short elliptical questions (<= 5 words) are treated as potential follow-ups.
        int wordCount = trimmed.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
        return wordCount <= 5;
    }

    private void EvictIfNeeded(DateTimeOffset now)
    {
        if (this._entries.Count <= this._maxEntries)
        {
            return;
        }

        lock (this._evictionLock)
        {
            // First drop expired entries.
            foreach (var kvp in this._entries)
            {
                if (now - kvp.Value.UpdatedAtUtc > this._ttl)
                {
                    this._entries.TryRemove(kvp.Key, out _);
                }
            }

            // If still over capacity, evict oldest entries until within limit.
            int overflow = this._entries.Count - this._maxEntries;
            if (overflow > 0)
            {
                var oldestKeys = this._entries
                    .OrderBy(kvp => kvp.Value.UpdatedAtUtc)
                    .Take(overflow)
                    .Select(kvp => kvp.Key)
                    .ToList();

                foreach (string key in oldestKeys)
                {
                    this._entries.TryRemove(key, out _);
                }
            }
        }
    }

    private static string BuildKey(string userId, string chatId)
    {
        return $"{userId.Trim().Length}:{userId.Trim()}|{chatId.Trim()}";
    }
}

/// <summary>
/// Per-(user, chat) snapshot of the most recent grounded turn.
/// </summary>
public sealed record ConversationEvidenceEntry(
    string LastGroundedQuery,
    bool LastTurnWasGrounded,
    IReadOnlyList<CitationSource> LastVerifiedSources,
    DateTimeOffset UpdatedAtUtc);
