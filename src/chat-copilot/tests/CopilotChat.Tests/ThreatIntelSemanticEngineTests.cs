// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using CopilotChat.WebApi.Services.ThreatIntelligence;
using Microsoft.SemanticKernel.AI.Embeddings;
using Xunit;

namespace CopilotChat.Tests;

[Trait("Category", "Unit")]
public sealed class ThreatIntelSemanticEngineTests : IDisposable
{
    private readonly string _tempDir;

    public ThreatIntelSemanticEngineTests()
    {
        this._tempDir = Path.Combine(Path.GetTempPath(), $"cyberllm-ti-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(this._tempDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(this._tempDir))
        {
            Directory.Delete(this._tempDir, recursive: true);
        }
    }

    [Fact]
    public void VectorMath_RejectsInvalidNaNInfinityAndZeroVectors()
    {
        var valid = MakeVector(1.0f);
        var zero = new float[ThreatIntelVectorMath.DefaultEmbeddingDimensions];
        var nanVec = MakeVector(1.0f);
        nanVec[5] = float.NaN;
        var infVec = MakeVector(1.0f);
        infVec[10] = float.PositiveInfinity;
        var shortVec = new float[128];

        Assert.True(ThreatIntelVectorMath.IsValidVector(valid));
        Assert.False(ThreatIntelVectorMath.IsValidVector(nanVec));
        Assert.False(ThreatIntelVectorMath.IsValidVector(infVec));
        Assert.False(ThreatIntelVectorMath.IsValidVector(shortVec));
        Assert.Equal(0.0, ThreatIntelVectorMath.CosineSimilarity(zero, valid));
        Assert.Equal(0.0, ThreatIntelVectorMath.CosineSimilarity(nanVec, valid));
        Assert.InRange(ThreatIntelVectorMath.CosineSimilarity(valid, valid), 0.999, 1.0001);
    }

    [Fact]
    public void PersistentCatalogue_SurvivesRestartAndPreservesDefaults()
    {
        var first = new ThreatIntelCatalogue(seedDefaults: true, storageDirectory: this._tempDir);
        Assert.Equal(10, first.GetAll().Count);

        var custom = new ThreatIntelDocument
        {
            DocumentId = "TI-CUSTOM-001",
            Title = "Custom Defensive Note",
            Category = "Defensive monitoring",
            Content = "Centralize audit logs using UTC timestamps.",
            SourceUrl = "https://example.org/custom"
        };
        Assert.Equal(ThreatIntelIngestionStatus.Added, first.Ingest(custom).Status);

        var reloaded = new ThreatIntelCatalogue(seedDefaults: true, storageDirectory: this._tempDir);
        Assert.Equal(11, reloaded.GetAll().Count);
        Assert.True(reloaded.TryGet("TI-CUSTOM-001", out var loadedDoc));
        Assert.Equal(custom.Content, loadedDoc!.Content);
        Assert.Equal(0, reloaded.CorruptedRecordCount);
    }

    [Fact]
    public void PersistentCatalogue_RejectsCorruptedHashRecordOnLoad()
    {
        var doc = new ThreatIntelDocument
        {
            DocumentId = "TI-CORRUPT-1",
            Title = "Tampered Doc",
            Content = "Tampered content after write.",
            SourceUrl = "https://example.org/tampered",
            ContentSha256 = "deadbeef"
        };

        string payload = JsonSerializer.Serialize(new { catalogueVersion = ThreatIntelCatalogue.CatalogueVersion, documents = new[] { doc } });
        File.WriteAllText(Path.Combine(this._tempDir, "catalogue.json"), payload);

        var loaded = new ThreatIntelCatalogue(seedDefaults: false, storageDirectory: this._tempDir);
        Assert.Empty(loaded.GetAll());
        Assert.Equal(1, loaded.CorruptedRecordCount);
        Assert.Contains(loaded.LoadWarnings, w => w.Contains("SHA-256", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task HybridRetrieval_ReusesPersistedEmbeddingsAcrossCalls()
    {
        var catalogue = new ThreatIntelCatalogue(seedDefaults: false, storageDirectory: this._tempDir);
        catalogue.Ingest(new ThreatIntelDocument
        {
            DocumentId = "TI-EMB-1",
            Title = "Windows Security Event Auditing Guide",
            Category = "Windows security events",
            Content = "Windows Event ID 4625 tracks failed account logons and 4624 tracks successful logons.",
            SourceUrl = "https://learn.microsoft.com/en-us/windows/security/"
        });

        var embedder = new CountingFakeEmbedder();
        var service = new ThreatIntelExplorerService(catalogue, chatCompletion: null, embeddingGeneration: embedder);

        var (_, _, first) = await service.AskAsync(new ThreatIntelAskRequest
        {
            Question = "Windows Event ID 4625 failed logons",
            UseLocalLlm = false
        });
        int callsAfterFirst = embedder.CallCount;
        Assert.Equal("Hybrid", first!.RetrievalMode);
        Assert.Equal("fake-nomic-768", first.EmbeddingModel);
        Assert.Equal(2, callsAfterFirst); // 1 query + 1 doc

        // Second query must reuse the cached document embedding (only 1 new query call).
        var (_, _, second) = await service.AskAsync(new ThreatIntelAskRequest
        {
            Question = "Windows Event ID 4624 successful logons",
            UseLocalLlm = false
        });
        Assert.Equal("Hybrid", second!.RetrievalMode);
        Assert.Equal(callsAfterFirst + 1, embedder.CallCount);
        Assert.Equal(1, catalogue.GetValidEmbeddingCount("fake-nomic-768"));
    }

    [Fact]
    public async Task HybridRetrieval_FallsBackExplicitlyToLexicalOnlyWhenOllamaUnavailable()
    {
        var catalogue = new ThreatIntelCatalogue(seedDefaults: true, storageDirectory: this._tempDir);
        var failingEmbedder = new ThrowingFakeEmbedder();
        var service = new ThreatIntelExplorerService(catalogue, chatCompletion: null, embeddingGeneration: failingEmbedder);

        var (_, _, response) = await service.AskAsync(new ThreatIntelAskRequest
        {
            Question = "What Windows Security Event IDs track failed and successful logons?",
            UseLocalLlm = false
        });

        Assert.Equal("LexicalOnly", response!.RetrievalMode);
        Assert.Null(response.EmbeddingModel);
        Assert.Equal("Sufficient", response.EvidenceStatus);
        Assert.Contains(response.Limitations, l => l.Contains("lexical-only", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(response.VerifiedCitations, c => c.DocumentId == "TI-DOC-006");
    }

    [Fact]
    public async Task HybridRetrieval_RejectsWeakSemanticOnlyIrrelevantQuery()
    {
        var catalogue = new ThreatIntelCatalogue(seedDefaults: false, storageDirectory: this._tempDir);
        catalogue.Ingest(new ThreatIntelDocument
        {
            DocumentId = "TI-SEC-1",
            Title = "Windows Security Event Auditing Guide",
            Content = "Event ID 4625 records failed account logon attempts.",
            SourceUrl = "https://learn.microsoft.com/en-us/windows/security/"
        });

        // Returns orthogonal / weak cosine (~0.20) with zero lexical overlap.
        var weakEmbedder = new ConstantVectorEmbedder(similarityTarget: 0.20f);
        var service = new ThreatIntelExplorerService(catalogue, chatCompletion: null, embeddingGeneration: weakEmbedder);

        var (_, _, response) = await service.AskAsync(new ThreatIntelAskRequest
        {
            Question = "Sourdough baking oven humidity",
            UseLocalLlm = false
        });

        Assert.Equal("Insufficient", response!.EvidenceStatus);
        Assert.Empty(response.VerifiedCitations);
    }

    private static float[] MakeVector(float value)
    {
        var vec = new float[ThreatIntelVectorMath.DefaultEmbeddingDimensions];
        vec[0] = value;
        return vec;
    }

    private sealed class CountingFakeEmbedder : ITextEmbeddingGeneration
    {
        public int CallCount { get; private set; }
        public IReadOnlyDictionary<string, string> Attributes { get; } =
            new Dictionary<string, string> { ["ModelId"] = "fake-nomic-768" };

        public Task<IList<ReadOnlyMemory<float>>> GenerateEmbeddingsAsync(IList<string> data, CancellationToken cancellationToken = default)
        {
            this.CallCount += data.Count;
            IList<ReadOnlyMemory<float>> list = data.Select(_ => new ReadOnlyMemory<float>(MakeVector(1.0f))).ToList();
            return Task.FromResult(list);
        }
    }

    private sealed class ThrowingFakeEmbedder : ITextEmbeddingGeneration
    {
        public IReadOnlyDictionary<string, string> Attributes { get; } =
            new Dictionary<string, string> { ["ModelId"] = "nomic-embed-text" };

        public Task<IList<ReadOnlyMemory<float>>> GenerateEmbeddingsAsync(IList<string> data, CancellationToken cancellationToken = default)
            => throw new InvalidOperationException("Simulated Ollama offline");
    }

    private sealed class ConstantVectorEmbedder : ITextEmbeddingGeneration
    {
        private readonly float _cos;
        private int _call;
        public ConstantVectorEmbedder(float similarityTarget) { this._cos = similarityTarget; }
        public IReadOnlyDictionary<string, string> Attributes { get; } =
            new Dictionary<string, string> { ["ModelId"] = "weak-embed" };

        public Task<IList<ReadOnlyMemory<float>>> GenerateEmbeddingsAsync(IList<string> data, CancellationToken cancellationToken = default)
        {
            var vec = new float[ThreatIntelVectorMath.DefaultEmbeddingDimensions];
            if (this._call++ == 0)
            {
                vec[0] = 1.0f;
            }
            else
            {
                vec[0] = this._cos;
                vec[1] = (float)Math.Sqrt(1.0 - (this._cos * this._cos));
            }
            return Task.FromResult<IList<ReadOnlyMemory<float>>>(new[] { new ReadOnlyMemory<float>(vec) });
        }
    }
}
