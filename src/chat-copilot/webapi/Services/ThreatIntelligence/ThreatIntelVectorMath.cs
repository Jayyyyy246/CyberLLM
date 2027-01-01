// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System;

namespace CopilotChat.WebApi.Services.ThreatIntelligence;

/// <summary>
/// Safe local vector validation and cosine similarity utilities for semantic retrieval.
/// </summary>
public static class ThreatIntelVectorMath
{
    public const int DefaultEmbeddingDimensions = 768;

    public static bool IsValidVector(float[]? vector, int expectedDimensions = DefaultEmbeddingDimensions)
    {
        if (vector is null || expectedDimensions <= 0 || vector.Length != expectedDimensions)
        {
            return false;
        }

        for (int i = 0; i < vector.Length; i++)
        {
            float v = vector[i];
            if (float.IsNaN(v) || float.IsInfinity(v))
            {
                return false;
            }
        }

        return true;
    }

    public static double CosineSimilarity(float[]? a, float[]? b, int expectedDimensions = DefaultEmbeddingDimensions)
    {
        if (!IsValidVector(a, expectedDimensions) || !IsValidVector(b, expectedDimensions))
        {
            return 0.0;
        }

        double dot = 0.0;
        double normA = 0.0;
        double normB = 0.0;

        for (int i = 0; i < expectedDimensions; i++)
        {
            double va = a![i];
            double vb = b![i];
            dot += va * vb;
            normA += va * va;
            normB += vb * vb;
        }

        if (normA <= 0.0 || normB <= 0.0)
        {
            // Zero-vector safeguard: return 0 instead of NaN.
            return 0.0;
        }

        double raw = dot / (Math.Sqrt(normA) * Math.Sqrt(normB));
        if (double.IsNaN(raw) || double.IsInfinity(raw))
        {
            return 0.0;
        }

        return Math.Max(0.0, Math.Min(1.0, raw));
    }
}
