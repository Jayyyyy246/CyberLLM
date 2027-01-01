// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System;
using System.Collections.Generic;

namespace CopilotChat.Tests.Evaluation.Unified;

/// <summary>
/// Transparent metric calculation with explicit formulas, denominators, and state tracking.
/// Never conflates NotMeasured or NotApplicable with a score of zero.
/// </summary>
public static class UnifiedMetricCalculator
{
    public static MetricValue Ratio(string name, int numerator, int denominator, string formula, string? notes = null)
    {
        if (denominator <= 0)
        {
            return new MetricValue
            {
                Name = name,
                State = MetricState.NotApplicable,
                Value = null,
                Numerator = numerator,
                Denominator = denominator,
                Formula = formula,
                Notes = notes ?? "Denominator is zero; metric is not applicable."
            };
        }

        return new MetricValue
        {
            Name = name,
            State = MetricState.Measured,
            Value = Math.Round((double)numerator / denominator, 4),
            Numerator = numerator,
            Denominator = denominator,
            Formula = formula,
            Notes = notes
        };
    }

    public static MetricValue NotMeasured(string name, string formula, string reason)
    {
        return new MetricValue
        {
            Name = name,
            State = MetricState.NotMeasured,
            Value = null,
            Formula = formula,
            Notes = reason
        };
    }

    public static MetricValue NotApplicable(string name, string formula, string reason)
    {
        return new MetricValue
        {
            Name = name,
            State = MetricState.NotApplicable,
            Value = null,
            Formula = formula,
            Notes = reason
        };
    }

    public static List<MetricValue> BinaryClassification(string prefix, int truePositives, int falsePositives, int falseNegatives)
    {
        var precision = Ratio(
            $"{prefix}_precision",
            truePositives,
            truePositives + falsePositives,
            "TP / (TP + FP)");

        var recall = Ratio(
            $"{prefix}_recall",
            truePositives,
            truePositives + falseNegatives,
            "TP / (TP + FN)");

        MetricValue f1;
        if (precision.State == MetricState.Measured && recall.State == MetricState.Measured &&
            (precision.Value!.Value + recall.Value!.Value) > 0.0)
        {
            double p = precision.Value.Value;
            double r = recall.Value.Value;
            f1 = new MetricValue
            {
                Name = $"{prefix}_f1",
                State = MetricState.Measured,
                Value = Math.Round((2.0 * p * r) / (p + r), 4),
                Formula = "2 * (Precision * Recall) / (Precision + Recall)"
            };
        }
        else
        {
            f1 = NotApplicable(
                $"{prefix}_f1",
                "2 * (Precision * Recall) / (Precision + Recall)",
                "Precision and/or recall undefined or sum to zero.");
        }

        return new List<MetricValue> { precision, recall, f1 };
    }

    public static List<MetricDefinition> GetStandardDefinitions()
    {
        return new List<MetricDefinition>
        {
            new() { Name = "pass_rate", Formula = "passed_cases / (total_cases - skipped_cases)", Denominator = "Executed (non-skipped) cases" },
            new() { Name = "evidence_sufficiency_accuracy", Formula = "correct_sufficiency_decisions / total_sufficiency_cases", Denominator = "Evaluated sufficiency cases" },
            new() { Name = "citation_precision", Formula = "valid_verified_citations / total_emitted_citations", Denominator = "Total verified citations emitted" },
            new() { Name = "unsupported_rejection_rate", Formula = "correctly_rejected_unsupported / total_unsupported_cases", Denominator = "Unsupported test cases" },
            new() { Name = "retrieval_hit_rate", Formula = "queries_with_any_relevant_doc_rel_ge_1_in_top_k / total_queries", Denominator = "All evaluated retrieval queries (K=3, rel >= 1)" },
            new() { Name = "highly_relevant_hit_rate", Formula = "queries_with_grade2_doc_in_top_k / total_queries", Denominator = "All evaluated retrieval queries (K=3, rel >= 2)" },
            new() { Name = "mrr", Formula = "sum(reciprocal_rank_i) / total_evaluated_queries (no relevant result contributes 0)", Denominator = "All evaluated queries" },
            new() { Name = "conditional_mrr", Formula = "sum(reciprocal_rank_i) / queries_with_positive_ground_truth_label", Denominator = "Queries with at least one positive relevance label (rel >= 1)" },
            new() { Name = "ndcg_at_k", Formula = "mean(DCG@K / IDCG@K), DCG = sum((2^rel - 1) / log2(i + 1))", Denominator = "Queries with graded relevance labels (IDCG > 0)" },
            new() { Name = "technique_precision_recall_f1", Formula = "TP/(TP+FP), TP/(TP+FN), 2PR/(P+R)", Denominator = "Ground-truth labelled MITRE technique predictions" }
        };
    }

    public static MetricValue CalculateMrr(string name, IReadOnlyList<(IReadOnlyList<string> RankedDocIds, IReadOnlyDictionary<string, int> GradedRelevance)> queries)
    {
        const string formula = "sum(reciprocal_rank_i) / total_evaluated_queries (no relevant result contributes 0)";
        if (queries is null || queries.Count == 0)
        {
            return NotMeasured(name, formula, "No queries were supplied for evaluation.");
        }

        double sum = 0.0;
        int queriesWithHit = 0;
        foreach ((IReadOnlyList<string> ranked, IReadOnlyDictionary<string, int> labels) in queries)
        {
            for (int i = 0; i < ranked.Count; i++)
            {
                if (labels.TryGetValue(ranked[i], out int rel) && rel > 0)
                {
                    sum += 1.0 / (i + 1);
                    queriesWithHit++;
                    break;
                }
            }
        }

        return new MetricValue
        {
            Name = name,
            State = MetricState.Measured,
            Value = Math.Round(sum / queries.Count, 4),
            Numerator = queriesWithHit,
            Denominator = queries.Count,
            Formula = formula,
            Notes = "Standard MRR: queries with no relevant result contribute 0 and remain in the denominator."
        };
    }

    public static MetricValue CalculateConditionalMrr(string name, IReadOnlyList<(IReadOnlyList<string> RankedDocIds, IReadOnlyDictionary<string, int> GradedRelevance)> queries)
    {
        const string formula = "sum(reciprocal_rank_i) / queries_with_positive_ground_truth_label";
        if (queries is null || queries.Count == 0)
        {
            return NotMeasured(name, formula, "No queries were supplied for evaluation.");
        }

        double sum = 0.0;
        int eligible = 0;
        foreach ((IReadOnlyList<string> ranked, IReadOnlyDictionary<string, int> labels) in queries)
        {
            bool hasRelevant = false;
            foreach (int rel in labels.Values)
            {
                if (rel > 0) { hasRelevant = true; break; }
            }
            if (!hasRelevant)
            {
                continue;
            }

            eligible++;
            for (int i = 0; i < ranked.Count; i++)
            {
                if (labels.TryGetValue(ranked[i], out int rel) && rel > 0)
                {
                    sum += 1.0 / (i + 1);
                    break;
                }
            }
        }

        if (eligible == 0)
        {
            return NotApplicable(name, formula, "No queries contained a positive ground-truth relevance label.");
        }

        return new MetricValue
        {
            Name = name,
            State = MetricState.Measured,
            Value = Math.Round(sum / eligible, 4),
            Numerator = eligible,
            Denominator = eligible,
            Formula = formula,
            Notes = "Conditional MRR restricted to queries with at least one positive ground-truth relevance label."
        };
    }

    public static MetricValue CalculateNdcgAtK(string name, IReadOnlyList<(IReadOnlyList<string> RankedDocIds, IReadOnlyDictionary<string, int> GradedRelevance)> queries, int k)
    {
        if (queries is null || queries.Count == 0 || k <= 0)
        {
            return NotApplicable(name, "mean(DCG@K / IDCG@K)", "No graded queries or invalid cutoff K.");
        }

        double sum = 0.0;
        int eligible = 0;
        foreach ((IReadOnlyList<string> ranked, IReadOnlyDictionary<string, int> labels) in queries)
        {
            var ideal = new List<int>(labels.Values);
            ideal.Sort((a, b) => b.CompareTo(a));
            double idcg = 0.0;
            for (int i = 0; i < Math.Min(k, ideal.Count); i++)
            {
                idcg += (Math.Pow(2.0, Math.Max(0, ideal[i])) - 1.0) / Math.Log2(i + 2.0);
            }
            if (idcg <= 0.0)
            {
                continue;
            }

            eligible++;
            double dcg = 0.0;
            for (int i = 0; i < Math.Min(k, ranked.Count); i++)
            {
                if (labels.TryGetValue(ranked[i], out int rel) && rel > 0)
                {
                    dcg += (Math.Pow(2.0, rel) - 1.0) / Math.Log2(i + 2.0);
                }
            }
            sum += dcg / idcg;
        }

        if (eligible == 0)
        {
            return NotApplicable(name, "mean(DCG@K / IDCG@K)", "No queries had IDCG > 0.");
        }

        return new MetricValue
        {
            Name = name,
            State = MetricState.Measured,
            Value = Math.Round(sum / eligible, 4),
            Numerator = eligible,
            Denominator = eligible,
            Formula = "mean(DCG@K / IDCG@K), DCG = sum((2^rel - 1) / log2(i + 1))"
        };
    }
}
