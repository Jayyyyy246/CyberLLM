// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CopilotChat.WebApi.Services.ThreatIntelligence;

/// <summary>
/// Persistent, local, versioned Threat Intelligence Knowledge Catalogue with
/// atomic JSON writes, SHA-256 integrity checks, duplicate detection, and
/// local embedding cache keyed by document content hash.
/// </summary>
public sealed class ThreatIntelCatalogue
{
    public const string CatalogueVersion = "TI-KB-2026.12-1.0.0";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    private readonly object _persistLock = new();
    private readonly string? _storageDirectory;
    private readonly string? _catalogueFilePath;
    private readonly string? _embeddingsFilePath;
    private readonly int _expectedDimensions;

    private readonly ConcurrentDictionary<string, ThreatIntelDocument> _documentsById =
        new(StringComparer.OrdinalIgnoreCase);

    private readonly ConcurrentDictionary<string, string> _hashToDocumentId =
        new(StringComparer.OrdinalIgnoreCase);

    private readonly ConcurrentDictionary<string, ThreatIntelEmbeddingEntry> _embeddingsById =
        new(StringComparer.OrdinalIgnoreCase);

    private readonly List<string> _loadWarnings = new();

    public ThreatIntelCatalogue(
        bool seedDefaults = true,
        string? storageDirectory = null,
        int expectedDimensions = ThreatIntelVectorMath.DefaultEmbeddingDimensions)
    {
        this._expectedDimensions = expectedDimensions > 0
            ? expectedDimensions
            : ThreatIntelVectorMath.DefaultEmbeddingDimensions;

        if (!string.IsNullOrWhiteSpace(storageDirectory))
        {
            this._storageDirectory = storageDirectory;
            this._catalogueFilePath = Path.Combine(storageDirectory, "catalogue.json");
            this._embeddingsFilePath = Path.Combine(storageDirectory, "embeddings.json");
            Directory.CreateDirectory(storageDirectory);
            this.LoadFromDisk();
        }

        if (seedDefaults)
        {
            bool addedAny = false;
            foreach (ThreatIntelDocument doc in BuildDefaultDocuments())
            {
                if (!this._documentsById.ContainsKey(doc.DocumentId))
                {
                    ThreatIntelIngestionResult res = this.Ingest(doc, persist: false);
                    if (res.Status == ThreatIntelIngestionStatus.Added)
                    {
                        addedAny = true;
                    }
                }
            }

            if (addedAny)
            {
                this.PersistCatalogue();
            }
        }
    }

    public int ExpectedDimensions => this._expectedDimensions;

    public int CorruptedRecordCount { get; private set; }

    public IReadOnlyList<string> LoadWarnings
    {
        get
        {
            lock (this._persistLock)
            {
                return this._loadWarnings.ToList();
            }
        }
    }

    public static string ComputeSha256(string content)
    {
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(content ?? string.Empty));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    public ThreatIntelIngestionResult Ingest(ThreatIntelDocument? document)
    {
        return this.Ingest(document, persist: true);
    }

    private ThreatIntelIngestionResult Ingest(ThreatIntelDocument? document, bool persist)
    {
        if (document is null)
        {
            return new ThreatIntelIngestionResult(ThreatIntelIngestionStatus.RejectedInvalid, string.Empty, "Document payload is null.");
        }

        if (string.IsNullOrWhiteSpace(document.DocumentId) ||
            string.IsNullOrWhiteSpace(document.Title) ||
            string.IsNullOrWhiteSpace(document.Content) ||
            string.IsNullOrWhiteSpace(document.SourceUrl))
        {
            return new ThreatIntelIngestionResult(
                ThreatIntelIngestionStatus.RejectedInvalid,
                document.DocumentId ?? string.Empty,
                "DocumentId, Title, Content, and SourceUrl are required.");
        }

        if (!Uri.TryCreate(document.SourceUrl, UriKind.Absolute, out Uri? uri) ||
            (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
        {
            return new ThreatIntelIngestionResult(
                ThreatIntelIngestionStatus.RejectedInvalid,
                document.DocumentId,
                "SourceUrl must be a valid HTTP/HTTPS URL.");
        }

        string computedHash = ComputeSha256(document.Content);
        if (!string.IsNullOrWhiteSpace(document.ContentSha256) &&
            !string.Equals(document.ContentSha256, computedHash, StringComparison.OrdinalIgnoreCase))
        {
            return new ThreatIntelIngestionResult(
                ThreatIntelIngestionStatus.IntegrityFailed,
                document.DocumentId,
                "Provided ContentSha256 does not match computed SHA-256 hash.");
        }

        if (this._documentsById.ContainsKey(document.DocumentId))
        {
            return new ThreatIntelIngestionResult(
                ThreatIntelIngestionStatus.DuplicateSkipped,
                document.DocumentId,
                $"Document ID '{document.DocumentId}' already exists; existing document was preserved.");
        }

        if (this._hashToDocumentId.TryGetValue(computedHash, out string? existingId))
        {
            return new ThreatIntelIngestionResult(
                ThreatIntelIngestionStatus.DuplicateSkipped,
                document.DocumentId,
                $"Duplicate content matches existing document '{existingId}'.");
        }

        SanitizationResult sanitized = UntrustedSnippetSanitizer.Sanitize(document.Content);

        var stored = new ThreatIntelDocument
        {
            DocumentId = document.DocumentId.Trim(),
            Title = document.Title.Trim(),
            Category = string.IsNullOrWhiteSpace(document.Category) ? "General Defensive" : document.Category.Trim(),
            Version = string.IsNullOrWhiteSpace(document.Version) ? CatalogueVersion : document.Version.Trim(),
            Content = sanitized.SanitizedText,
            PrimarySourceName = document.PrimarySourceName?.Trim() ?? string.Empty,
            SourceUrl = document.SourceUrl.Trim(),
            PublicationDate = string.IsNullOrWhiteSpace(document.PublicationDate) ? null : document.PublicationDate.Trim(),
            ContentSha256 = ComputeSha256(sanitized.SanitizedText),
            QuarantinedDirectiveCount = sanitized.QuarantinedCount
        };

        this._documentsById[stored.DocumentId] = stored;
        this._hashToDocumentId[computedHash] = stored.DocumentId;
        this._hashToDocumentId[stored.ContentSha256] = stored.DocumentId;

        if (persist)
        {
            this.PersistCatalogue();
        }

        return new ThreatIntelIngestionResult(
            ThreatIntelIngestionStatus.Added,
            stored.DocumentId,
            sanitized.QuarantinedCount > 0
                ? $"Ingested '{stored.DocumentId}' with {sanitized.QuarantinedCount} untrusted directive line(s) quarantined."
                : $"Ingested '{stored.DocumentId}' successfully.");
    }

    public bool TryGetEmbedding(string documentId, string expectedModel, out ThreatIntelEmbeddingEntry? entry)
    {
        entry = null;
        if (!this._documentsById.TryGetValue(documentId, out ThreatIntelDocument? doc))
        {
            return false;
        }

        if (!this._embeddingsById.TryGetValue(documentId, out ThreatIntelEmbeddingEntry? cached))
        {
            return false;
        }

        if (!string.Equals(cached.ContentSha256, doc.ContentSha256, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(cached.Model, expectedModel, StringComparison.OrdinalIgnoreCase) ||
            !ThreatIntelVectorMath.IsValidVector(cached.Vector, this._expectedDimensions))
        {
            return false;
        }

        entry = cached;
        return true;
    }

    public bool StoreEmbedding(string documentId, string model, float[] vector)
    {
        if (!this._documentsById.TryGetValue(documentId, out ThreatIntelDocument? doc) ||
            !ThreatIntelVectorMath.IsValidVector(vector, this._expectedDimensions))
        {
            return false;
        }

        this._embeddingsById[doc.DocumentId] = new ThreatIntelEmbeddingEntry
        {
            DocumentId = doc.DocumentId,
            ContentSha256 = doc.ContentSha256,
            Version = doc.Version,
            Model = model,
            Vector = vector
        };

        this.PersistEmbeddings();
        return true;
    }

    public int GetValidEmbeddingCount(string? model = null)
    {
        return this._embeddingsById.Values.Count(e =>
            this._documentsById.TryGetValue(e.DocumentId, out ThreatIntelDocument? doc) &&
            string.Equals(e.ContentSha256, doc.ContentSha256, StringComparison.OrdinalIgnoreCase) &&
            (string.IsNullOrWhiteSpace(model) || string.Equals(e.Model, model, StringComparison.OrdinalIgnoreCase)) &&
            ThreatIntelVectorMath.IsValidVector(e.Vector, this._expectedDimensions));
    }

    public IReadOnlyList<ThreatIntelDocument> GetAll()
    {
        return this._documentsById.Values
            .OrderBy(d => d.DocumentId, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public bool TryGet(string documentId, out ThreatIntelDocument? document)
    {
        return this._documentsById.TryGetValue(documentId, out document);
    }

    private void LoadFromDisk()
    {
        lock (this._persistLock)
        {
            if (this._catalogueFilePath is not null && File.Exists(this._catalogueFilePath))
            {
                try
                {
                    string json = File.ReadAllText(this._catalogueFilePath);
                    PersistedCatalogueFile? file = JsonSerializer.Deserialize<PersistedCatalogueFile>(json, JsonOptions);
                    if (file?.Documents is not null)
                    {
                        foreach (ThreatIntelDocument doc in file.Documents)
                        {
                            if (doc is null || string.IsNullOrWhiteSpace(doc.DocumentId) || string.IsNullOrWhiteSpace(doc.Content))
                            {
                                this.CorruptedRecordCount++;
                                this._loadWarnings.Add("Rejected malformed persisted document entry during load.");
                                continue;
                            }

                            string computed = ComputeSha256(doc.Content);
                            if (string.IsNullOrWhiteSpace(doc.ContentSha256) ||
                                !string.Equals(doc.ContentSha256, computed, StringComparison.OrdinalIgnoreCase))
                            {
                                this.CorruptedRecordCount++;
                                this._loadWarnings.Add($"Rejected corrupted document '{doc.DocumentId}': SHA-256 integrity mismatch.");
                                continue;
                            }

                            if (!this._documentsById.TryAdd(doc.DocumentId, doc))
                            {
                                this._loadWarnings.Add($"Skipped duplicate persisted document ID '{doc.DocumentId}'.");
                                continue;
                            }

                            this._hashToDocumentId[computed] = doc.DocumentId;
                        }
                    }
                }
                catch (JsonException)
                {
                    this.CorruptedRecordCount++;
                    this._loadWarnings.Add("Persisted catalogue JSON could not be parsed; corrupted file ignored.");
                }
            }

            if (this._embeddingsFilePath is not null && File.Exists(this._embeddingsFilePath))
            {
                try
                {
                    string json = File.ReadAllText(this._embeddingsFilePath);
                    PersistedEmbeddingsFile? file = JsonSerializer.Deserialize<PersistedEmbeddingsFile>(json, JsonOptions);
                    if (file?.Entries is not null)
                    {
                        foreach (ThreatIntelEmbeddingEntry entry in file.Entries)
                        {
                            if (entry is null ||
                                string.IsNullOrWhiteSpace(entry.DocumentId) ||
                                !ThreatIntelVectorMath.IsValidVector(entry.Vector, this._expectedDimensions))
                            {
                                this.CorruptedRecordCount++;
                                this._loadWarnings.Add($"Rejected invalid persisted embedding for '{entry?.DocumentId ?? "unknown"}'.");
                                continue;
                            }

                            if (this._documentsById.TryGetValue(entry.DocumentId, out ThreatIntelDocument? doc) &&
                                string.Equals(entry.ContentSha256, doc.ContentSha256, StringComparison.OrdinalIgnoreCase))
                            {
                                this._embeddingsById[entry.DocumentId] = entry;
                            }
                        }
                    }
                }
                catch (JsonException)
                {
                    this.CorruptedRecordCount++;
                    this._loadWarnings.Add("Persisted embeddings JSON could not be parsed; embeddings will regenerate when available.");
                }
            }
        }
    }

    private void PersistCatalogue()
    {
        if (this._catalogueFilePath is null)
        {
            return;
        }

        lock (this._persistLock)
        {
            var payload = new PersistedCatalogueFile
            {
                CatalogueVersion = CatalogueVersion,
                Documents = this.GetAll().ToList()
            };
            WriteFileAtomically(this._catalogueFilePath, JsonSerializer.Serialize(payload, JsonOptions));
        }
    }

    private void PersistEmbeddings()
    {
        if (this._embeddingsFilePath is null)
        {
            return;
        }

        lock (this._persistLock)
        {
            var payload = new PersistedEmbeddingsFile
            {
                Dimensions = this._expectedDimensions,
                Entries = this._embeddingsById.Values
                    .OrderBy(e => e.DocumentId, StringComparer.OrdinalIgnoreCase)
                    .ToList()
            };
            WriteFileAtomically(this._embeddingsFilePath, JsonSerializer.Serialize(payload, JsonOptions));
        }
    }

    private static void WriteFileAtomically(string targetPath, string content)
    {
        string tempPath = $"{targetPath}.tmp";
        File.WriteAllText(tempPath, content, Encoding.UTF8);
        File.Move(tempPath, targetPath, overwrite: true);
    }

    private sealed class PersistedCatalogueFile
    {
        public string CatalogueVersion { get; set; } = string.Empty;
        public List<ThreatIntelDocument> Documents { get; set; } = new();
    }

    private sealed class PersistedEmbeddingsFile
    {
        public int Dimensions { get; set; }
        public List<ThreatIntelEmbeddingEntry> Entries { get; set; } = new();
    }

    private static IReadOnlyList<ThreatIntelDocument> BuildDefaultDocuments()
    {
        return new[]
        {
            new ThreatIntelDocument
            {
                DocumentId = "TI-DOC-001",
                Title = "MITRE ATT&CK Matrix Concepts",
                Category = "MITRE ATT&CK concepts",
                Version = "1.0.0",
                PrimarySourceName = "MITRE ATT&CK Enterprise Matrix",
                SourceUrl = "https://attack.mitre.org/",
                PublicationDate = null,
                Content = "MITRE ATT&CK organizes adversary behavior into tactics (the tactical goal, such as Credential Access or Privilege Escalation) and techniques (how a goal may be achieved, such as T1110 Brute Force or T1078 Valid Accounts). Defenders use ATT&CK to map detections, assess visibility gaps, and prioritize mitigations such as multi-factor authentication (M1032) and account use policies (M1036). A single log alert is a triage indicator and never proves a technique was executed."
            },
            new ThreatIntelDocument
            {
                DocumentId = "TI-DOC-002",
                Title = "Defensive Threat Analysis Fundamentals",
                Category = "Defensive threat analysis",
                Version = "1.0.0",
                PrimarySourceName = "NIST SP 800-150 (Cyber Threat Information Sharing)",
                SourceUrl = "https://csrc.nist.gov/publications/detail/sp/800-150/final",
                PublicationDate = "2016-10",
                Content = "Effective defensive threat analysis separates verified observations (timestamps, event IDs, normalized fields) from analytical hypotheses. Analysts evaluate data quality, validate source provenance, correlate multiple independent telemetry sources, and document evidence gaps before recommending response actions. Structured cyber threat information supports consistent triage while avoiding premature attribution."
            },
            new ThreatIntelDocument
            {
                DocumentId = "TI-DOC-003",
                Title = "Malware Terminology and Defensive Behaviour",
                Category = "Malware terminology and defensive behaviour",
                Version = "1.0.0",
                PrimarySourceName = "CISA Cyber Threats and Advisories",
                SourceUrl = "https://www.cisa.gov/topics/cyber-threats-and-advisories",
                PublicationDate = null,
                Content = "Defenders classify malicious software by observable behaviour rather than file names alone. Common defensive categories include ransomware (unauthorized encryption of data), trojans (disguised programs), spyware (unauthorized monitoring), worms (self-propagating software), and wipers (destructive deletion). Defensive controls emphasize application allowlisting, endpoint detection telemetry, isolated immutable backups, and rapid containment rather than executing unknown samples."
            },
            new ThreatIntelDocument
            {
                DocumentId = "TI-DOC-004",
                Title = "Authentication Threats and Credential Protections",
                Category = "Authentication threats",
                Version = "1.0.0",
                PrimarySourceName = "NIST SP 800-63B (Digital Identity Guidelines)",
                SourceUrl = "https://pages.nist.gov/800-63-3/sp800-63b.html",
                PublicationDate = "2017-06",
                Content = "Authentication threats include password guessing, credential stuffing (reusing leaked credentials across services), password spraying (trying common passwords across many accounts), and phishing. Primary defenses include phishing-resistant multi-factor authentication (MFA), rate limiting, account lockout policies balanced against denial-of-service risk, screening against breached-password lists, and monitoring failed-to-successful logon sequences."
            },
            new ThreatIntelDocument
            {
                DocumentId = "TI-DOC-005",
                Title = "Privilege Escalation Concepts and Least Privilege",
                Category = "Privilege escalation concepts",
                Version = "1.0.0",
                PrimarySourceName = "OWASP Cheat Sheet Series",
                SourceUrl = "https://cheatsheetseries.owasp.org/",
                PublicationDate = null,
                Content = "Privilege escalation refers to gaining higher permissions than originally granted—either vertically (standard user to administrator) or horizontally (accessing another user's resources). Defenders reduce exposure through least-privilege access, role-based access control (RBAC), removing unnecessary local administrator rights, auditing elevation commands (such as sudo), and verifying privileged actions against approved change tickets."
            },
            new ThreatIntelDocument
            {
                DocumentId = "TI-DOC-006",
                Title = "Windows Security Event Auditing Guide",
                Category = "Windows security events",
                Version = "1.0.0",
                PrimarySourceName = "Microsoft Learn — Security Auditing",
                SourceUrl = "https://learn.microsoft.com/en-us/windows/security/threat-protection/auditing/security-auditing-overview",
                PublicationDate = null,
                Content = "Key Windows Security Event IDs for authentication and privilege monitoring include: 4624 (successful account logon), 4625 (failed account logon), 4672 (special privileges assigned to a new logon), 4728 and 4732 (members added to security-enabled global or local groups), and 4740 (user account locked out). Because 4672 is routinely logged for authorized administrators, defenders correlate it with logon type, source IP, and change records."
            },
            new ThreatIntelDocument
            {
                DocumentId = "TI-DOC-007",
                Title = "Linux Authentication Logs and Threat Detection",
                Category = "Linux authentication logs",
                Version = "1.0.0",
                PrimarySourceName = "CISA Event Logging and Threat Detection",
                SourceUrl = "https://www.cisa.gov/resources-tools/resources/best-practices-event-logging-and-threat-detection",
                PublicationDate = null,
                Content = "Linux authentication telemetry typically resides in /var/log/auth.log, /var/log/secure, or systemd journald. Relevant entries include sshd 'Failed password' and 'Accepted password' records, PAM authentication errors, and sudo command executions. Traditional syslog entries omit the year and rely on local clock accuracy, so defenders should synchronize clocks via NTP and forward logs to centralized UTC storage."
            },
            new ThreatIntelDocument
            {
                DocumentId = "TI-DOC-008",
                Title = "Incident Response Lifecycle Fundamentals",
                Category = "Incident response fundamentals",
                Version = "1.0.0",
                PrimarySourceName = "NIST SP 800-61 Rev. 2 (Incident Handling Guide)",
                SourceUrl = "https://csrc.nist.gov/publications/detail/sp/800-61/rev-2/final",
                PublicationDate = "2012-08",
                Content = "The NIST incident response lifecycle consists of four core phases: (1) Preparation, (2) Detection and Analysis, (3) Containment, Eradication, and Recovery, and (4) Post-Incident Activity (lessons learned). During detection and analysis, responders preserve original evidence, maintain chronological UTC timelines, document confirmed facts separately from hypotheses, and avoid premature remediation that destroys volatile artifacts."
            },
            new ThreatIntelDocument
            {
                DocumentId = "TI-DOC-009",
                Title = "Defensive Monitoring and Telemetry Integrity",
                Category = "Defensive monitoring",
                Version = "1.0.0",
                PrimarySourceName = "Microsoft Learn — Security Documentation",
                SourceUrl = "https://learn.microsoft.com/en-us/security/",
                PublicationDate = null,
                Content = "Defensive monitoring relies on centralized, tamper-evident log collection covering identity, endpoint, network, and cloud control planes. High-signal alerting prioritizes actionable sequences—such as repeated failures followed by success or unexpected group membership changes—while managing false positives through baselining, deduplication, and explicit documentation of telemetry blind spots."
            },
            new ThreatIntelDocument
            {
                DocumentId = "TI-DOC-010",
                Title = "Mitigation and System Hardening Concepts",
                Category = "Mitigation and hardening concepts",
                Version = "1.0.0",
                PrimarySourceName = "CISA Shields Up & Hardening Guidance",
                SourceUrl = "https://www.cisa.gov/shields-up",
                PublicationDate = null,
                Content = "System hardening reduces the attack surface by disabling unused services and ports, enforcing default-deny egress and ingress firewall policies, applying timely security updates, enforcing multi-factor authentication on remote access and privileged accounts, enabling centralized audit logging, and maintaining tested offline backups. Defense in depth ensures no single control failure results in complete exposure."
            }
        };
    }
}
