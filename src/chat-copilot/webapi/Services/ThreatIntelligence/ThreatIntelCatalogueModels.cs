// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace CopilotChat.WebApi.Services.ThreatIntelligence;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ThreatIntelRetrievalStrategy
{
    Hybrid,
    LexicalOnly,
    SemanticOnly
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ThreatIntelIngestionStatus
{
    Added,
    DuplicateSkipped,
    IntegrityFailed,
    RejectedInvalid
}

/// <summary>
/// A versioned, concise defensive cybersecurity knowledge document with primary-source provenance.
/// </summary>
public sealed class ThreatIntelDocument
{
    public string DocumentId { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;

    public string Category { get; set; } = string.Empty;

    public string Version { get; set; } = string.Empty;

    public string Content { get; set; } = string.Empty;

    public string PrimarySourceName { get; set; } = string.Empty;

    public string SourceUrl { get; set; } = string.Empty;

    public string? PublicationDate { get; set; }

    public string ContentSha256 { get; set; } = string.Empty;

    public int QuarantinedDirectiveCount { get; set; }
}

/// <summary>
/// Stored embedding entry tied to a document's content hash and embedding model.
/// </summary>
public sealed class ThreatIntelEmbeddingEntry
{
    public string DocumentId { get; set; } = string.Empty;

    public string ContentSha256 { get; set; } = string.Empty;

    public string Version { get; set; } = string.Empty;

    public string Model { get; set; } = string.Empty;

    public float[] Vector { get; set; } = Array.Empty<float>();
}

/// <summary>
/// Result of attempting to ingest a document into the Threat Intelligence catalogue.
/// </summary>
public sealed record ThreatIntelIngestionResult(
    ThreatIntelIngestionStatus Status,
    string DocumentId,
    string Message);

/// <summary>
/// Request payload for <c>POST /threat-intelligence/ask</c>.
/// </summary>
public sealed class ThreatIntelAskRequest
{
    public string Question { get; set; } = string.Empty;

    public string? PreviousQuestion { get; set; }

    public bool UseLocalLlm { get; set; } = true;
}

/// <summary>
/// Metadata reference for a retrieved or verified knowledge document.
/// </summary>
public sealed class ThreatIntelSourceReference
{
    public string DocumentId { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;

    public string Category { get; set; } = string.Empty;

    public string Version { get; set; } = string.Empty;

    public string PrimarySourceName { get; set; } = string.Empty;

    public string SourceUrl { get; set; } = string.Empty;

    public string? PublicationDate { get; set; }

    public double RelevanceScore { get; set; }

    public double LexicalScore { get; set; }

    public double? SemanticScore { get; set; }

    public double CombinedScore { get; set; }

    public string Snippet { get; set; } = string.Empty;
}

/// <summary>
/// Response returned by <see cref="ThreatIntelExplorerService.AskAsync"/>.
/// </summary>
public sealed class ThreatIntelAskResponse
{
    public string Answer { get; set; } = string.Empty;

    public string EvidenceStatus { get; set; } = string.Empty;

    public string RetrievalMode { get; set; } = "LexicalOnly";

    public string? EmbeddingModel { get; set; }

    public string CatalogueVersion { get; set; } = string.Empty;

    public List<ThreatIntelSourceReference> RetrievedDocuments { get; set; } = new();

    public List<ThreatIntelSourceReference> VerifiedCitations { get; set; } = new();

    public List<string> Limitations { get; set; } = new();

    public List<string> CatalogueWarnings { get; set; } = new();

    public List<string> FabricatedAttributionWarnings { get; set; } = new();

    public int QuarantinedDirectiveCount { get; set; }

    public bool UsedLocalLlm { get; set; }

    public bool IsReadOnly { get; set; } = true;
}

/// <summary>
/// Summary returned by <c>GET /threat-intelligence/catalogue</c>.
/// </summary>
public sealed class ThreatIntelCatalogueSummary
{
    public string CatalogueVersion { get; set; } = string.Empty;

    public int DocumentCount { get; set; }

    public int EmbeddedDocumentCount { get; set; }

    public int CorruptedRecordCount { get; set; }

    public string? EmbeddingModel { get; set; }

    public List<string> CatalogueWarnings { get; set; } = new();

    public List<ThreatIntelSourceReference> Documents { get; set; } = new();
}

/// <summary>
/// Health/status summary returned by <c>GET /threat-intelligence/status</c>.
/// Never exposes private filesystem paths or secrets.
/// </summary>
public sealed class ThreatIntelStatusResponse
{
    public string CatalogueVersion { get; set; } = string.Empty;

    public int DocumentCount { get; set; }

    public int EmbeddedDocumentCount { get; set; }

    public int CorruptedRecordCount { get; set; }

    public string? EmbeddingModel { get; set; }

    public bool SemanticConfigured { get; set; }

    public bool IsReadOnly { get; set; } = true;
}
