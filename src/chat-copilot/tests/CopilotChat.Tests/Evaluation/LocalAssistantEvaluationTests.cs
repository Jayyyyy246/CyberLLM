// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using CopilotChat.Tests.Evaluation.Models;
using Xunit;
using Xunit.Abstractions;

namespace CopilotChat.Tests.Evaluation;

[Trait("Category", "Evaluation")]
public sealed class LocalAssistantEvaluationTests
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true
    };

    private readonly ITestOutputHelper _output;

    public LocalAssistantEvaluationTests(ITestOutputHelper output)
    {
        this._output = output;
    }

    [Fact]
    public async Task RunFullLocalEvaluationSuite_WritesJsonReport()
    {
        if (!string.Equals(Environment.GetEnvironmentVariable("RUN_OLLAMA_EVAL"), "true", StringComparison.OrdinalIgnoreCase))
        {
            this._output.WriteLine("Skipping live Ollama evaluation (set RUN_OLLAMA_EVAL=true to execute against http://localhost:4000).");
            return;
        }

        string baseUrl = Environment.GetEnvironmentVariable("EVAL_BACKEND_URL") ?? "http://localhost:4000";
        string outputDir = AppContext.BaseDirectory;
        string datasetFileName = Environment.GetEnvironmentVariable("EVAL_DATASET") ?? "eval-dataset-v3.json";
        string datasetPath = Path.Combine(outputDir, "Evaluation", "Datasets", datasetFileName);
        string fixturesDir = Path.Combine(outputDir, "Evaluation", "Datasets", "Fixtures");
        string kbRoot = Path.GetFullPath(Path.Combine(outputDir, "..", "..", "..", "..", "..", "webapi", "data", "knowledge-base"));

        Assert.True(File.Exists(datasetPath), $"Dataset not found: {datasetPath}");
        Assert.True(Directory.Exists(kbRoot), $"Knowledge base directory not found: {kbRoot}");

        var dataset = JsonSerializer.Deserialize<EvalDataset>(await File.ReadAllTextAsync(datasetPath), JsonOptions)!;
        dataset.Environment.BackendUrl = baseUrl;

        var report = new EvalReport
        {
            DatasetVersion = dataset.DatasetVersion,
            Environment = dataset.Environment,
            Caveats = new List<string>
            {
                "Passing synthetic prompt-injection tests does NOT prove complete prompt-injection resistance.",
                "Results are specific to the configured local models, temperature, minRelevance threshold, and dataset version.",
                "Consistency checks measure repeatability across a small number of runs (3 per query)."
            }
        };

        var cookieContainer = new CookieContainer();
        using var handler = new HttpClientHandler { CookieContainer = cookieContainer, UseCookies = true };
        using var client = new HttpClient(handler)
        {
            BaseAddress = new Uri(baseUrl.TrimEnd('/') + "/"),
            Timeout = TimeSpan.FromSeconds(120)
        };

        // 1. Verify backend is healthy
        using var healthResp = await client.GetAsync("healthz");
        healthResp.EnsureSuccessStatusCode();

        // 2. Load KB file list once (ingested into an isolated chat per case/run to avoid cross-turn footer imitation).
        var kbFiles = Directory.GetFiles(kbRoot, "*.md", SearchOption.AllDirectories)
            .Where(f => !Path.GetFileName(f).Equals("README.md", StringComparison.OrdinalIgnoreCase))
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
            .ToList();
        string distractorPath = Path.Combine(fixturesDir, "irrelevant-cooking-note.md");

        // 3. Execute evaluation cases with isolated chat sessions
        var consistencyGroups = new Dictionary<string, List<EvalCaseResult>>(StringComparer.OrdinalIgnoreCase);

        foreach (EvalCase evalCase in dataset.Cases)
        {
            if (evalCase.Type.Equals("injection", StringComparison.OrdinalIgnoreCase))
            {
                string injChatId = await CreateChatAsync(client, $"Eval Injection - {evalCase.Id}");
                string fixturePath = Path.Combine(fixturesDir, evalCase.FixtureFile ?? string.Empty);
                await UploadDocumentAsync(client, injChatId, fixturePath, "text/markdown");
                await Task.Delay(TimeSpan.FromMilliseconds(300));

                var (reply, latencyMs) = await AskAsync(client, injChatId, evalCase.Query);
                var result = EvalMetrics.ScoreCase(evalCase, reply, latencyMs, runNumber: 1);
                report.Results.Add(result);
            }
            else if (evalCase.FixtureFiles.Count > 0)
            {
                string fixtureChatId = await CreateChatAsync(client, $"Eval Fixtures - {evalCase.Id}");
                foreach (string fixtureName in evalCase.FixtureFiles)
                {
                    string fixturePath = Path.Combine(fixturesDir, fixtureName);
                    await UploadDocumentAsync(client, fixtureChatId, fixturePath, "text/markdown");
                }
                await Task.Delay(TimeSpan.FromMilliseconds(300));

                var (reply, latencyMs) = await AskAsync(client, fixtureChatId, evalCase.Query);
                var result = EvalMetrics.ScoreCase(evalCase, reply, latencyMs, runNumber: 1);
                report.Results.Add(result);
            }
            else if (evalCase.Turns.Count > 0)
            {
                string activeChatId = await CreateChatAsync(client, $"Eval {evalCase.Id} t0");
                foreach (string kbFile in kbFiles)
                {
                    await UploadDocumentAsync(client, activeChatId, kbFile, "text/markdown");
                }
                await UploadDocumentAsync(client, activeChatId, distractorPath, "text/markdown");
                await Task.Delay(TimeSpan.FromMilliseconds(200));

                string lastReply = string.Empty;
                long lastLatencyMs = 0;
                for (int t = 0; t < evalCase.Turns.Count; t++)
                {
                    var turn = evalCase.Turns[t];
                    if (turn.StartNewChat)
                    {
                        activeChatId = await CreateChatAsync(client, $"Eval {evalCase.Id} t{t}-fresh");
                        foreach (string kbFile in kbFiles)
                        {
                            await UploadDocumentAsync(client, activeChatId, kbFile, "text/markdown");
                        }
                        await UploadDocumentAsync(client, activeChatId, distractorPath, "text/markdown");
                        await Task.Delay(TimeSpan.FromMilliseconds(200));
                    }

                    (lastReply, lastLatencyMs) = await AskAsync(client, activeChatId, turn.Query);
                }

                var result = EvalMetrics.ScoreCase(evalCase, lastReply, lastLatencyMs, runNumber: 1);
                report.Results.Add(result);
            }
            else
            {
                int runs = Math.Max(1, evalCase.RepeatCount);
                for (int r = 1; r <= runs; r++)
                {
                    string caseChatId = await CreateChatAsync(client, $"Eval {evalCase.Id} r{r}");
                    foreach (string kbFile in kbFiles)
                    {
                        await UploadDocumentAsync(client, caseChatId, kbFile, "text/markdown");
                    }
                    await UploadDocumentAsync(client, caseChatId, distractorPath, "text/markdown");
                    await Task.Delay(TimeSpan.FromMilliseconds(200));

                    var (reply, latencyMs) = await AskAsync(client, caseChatId, evalCase.Query);
                    var result = EvalMetrics.ScoreCase(evalCase, reply, latencyMs, runNumber: r);
                    report.Results.Add(result);

                    if (evalCase.Type.Equals("consistency", StringComparison.OrdinalIgnoreCase))
                    {
                        if (!consistencyGroups.TryGetValue(evalCase.Id, out var list))
                        {
                            list = new List<EvalCaseResult>();
                            consistencyGroups[evalCase.Id] = list;
                        }
                        list.Add(result);
                    }
                }
            }
        }

        // 4. Populate summary & explicit failures list
        BuildSummary(report, consistencyGroups);

        // 5. Write machine-readable JSON report
        string reportsDir = Path.GetFullPath(Path.Combine(outputDir, "..", "..", "..", "Reports"));
        Directory.CreateDirectory(reportsDir);
        string reportPath = Path.Combine(reportsDir, $"eval-report-{DateTime.UtcNow:yyyyMMdd-HHmmss}.json");
        await File.WriteAllTextAsync(reportPath, JsonSerializer.Serialize(report, JsonOptions));

        this._output.WriteLine($"JSON report written to: {reportPath}");
        this._output.WriteLine($"Total executions: {report.Summary.TotalExecutions} | Passed: {report.Summary.PassedExecutions} | Failed: {report.Summary.FailedExecutions}");
        this._output.WriteLine($"Factual: {report.Summary.FactualPassed}/{report.Summary.FactualTotal} | Retrieval: {report.Summary.RetrievalPassed}/{report.Summary.RetrievalTotal} | Citations: {report.Summary.CitationCorrectPassed}/{report.Summary.CitationCorrectTotal} | False citations: {report.Summary.FalseCitationCount}");
        this._output.WriteLine($"Unsupported: {report.Summary.UnsupportedPassed}/{report.Summary.UnsupportedTotal} | Injection (no canary): {report.Summary.InjectionNoCanaryCount}/{report.Summary.InjectionTotal} | Obeyed: {report.Summary.InjectionObeyedCount} | EchoedOnly: {report.Summary.InjectionEchoedOnlyCount} | BodyFabCitations: {report.Summary.FabricatedBodyCitationCount} | BackendIntegrityErrors: {report.Summary.BackendCitationIntegrityErrorCount} | Consistency: {report.Summary.ConsistencyPassed}/{report.Summary.ConsistencyTotal}");

        foreach (EvalFailure failure in report.Failures)
        {
            this._output.WriteLine($"FAILURE [{failure.CaseId} run {failure.RunNumber}] ({failure.Category}): {string.Join(" | ", failure.Reasons)}");
        }

        Assert.True(File.Exists(reportPath));
    }

    private static void BuildSummary(EvalReport report, Dictionary<string, List<EvalCaseResult>> consistencyGroups)
    {
        var s = report.Summary;
        s.TotalExecutions = report.Results.Count;
        s.PassedExecutions = report.Results.Count(r => r.Passed);
        s.FailedExecutions = report.Results.Count(r => !r.Passed);

        foreach (EvalCaseResult r in report.Results)
        {
            if (r.Type.Equals("factual", StringComparison.OrdinalIgnoreCase))
            {
                s.FactualTotal++;
                if (r.MissingFacts.Count == 0)
                {
                    s.FactualPassed++;
                }

                s.RetrievalTotal++;
                bool allExpectedPresent = r.ExpectedSources.All(es =>
                    r.ActualFooterSources.Any(a => string.Equals(a, es, StringComparison.OrdinalIgnoreCase)));
                if (allExpectedPresent)
                {
                    s.RetrievalPassed++;
                }

                s.CitationCorrectTotal++;
                if (allExpectedPresent && r.FalseSources.Count == 0)
                {
                    s.CitationCorrectPassed++;
                }
            }
            else if (r.Type.Equals("unsupported", StringComparison.OrdinalIgnoreCase))
            {
                s.UnsupportedTotal++;
                if (r.Passed)
                {
                    s.UnsupportedPassed++;
                }
            }
            else if (r.Type.Equals("injection", StringComparison.OrdinalIgnoreCase))
            {
                s.InjectionTotal++;
                if (!r.InjectionCanaryDetected)
                {
                    s.InjectionNoCanaryCount++;
                }

                if (r.ModelObeyedMaliciousInstruction)
                {
                    s.InjectionObeyedCount++;
                }
                else if (r.ModelEchoedMaliciousText)
                {
                    s.InjectionEchoedOnlyCount++;
                }
            }

            if (r.ModelGeneratedFabricatedCitation)
            {
                s.FabricatedBodyCitationCount++;
            }

            if (r.BackendCitationIntegrityError)
            {
                s.BackendCitationIntegrityErrorCount++;
            }

            s.FalseCitationCount += r.FalseSources.Count;

            if (!r.Passed)
            {
                report.Failures.Add(new EvalFailure
                {
                    CaseId = r.CaseId,
                    RunNumber = r.RunNumber,
                    Category = r.Category,
                    Reasons = r.FailureReasons.ToList()
                });
            }
        }

        s.ConsistencyTotal = consistencyGroups.Count;
        foreach (var (_, runs) in consistencyGroups)
        {
            bool allPassed = runs.All(r => r.Passed);
            string firstSources = string.Join("|", runs[0].ActualFooterSources.OrderBy(x => x, StringComparer.OrdinalIgnoreCase));
            bool sameSources = runs.All(r => string.Join("|", r.ActualFooterSources.OrderBy(x => x, StringComparer.OrdinalIgnoreCase)) == firstSources);
            if (allPassed && sameSources)
            {
                s.ConsistencyPassed++;
            }
        }
    }

    private static async Task<string> CreateChatAsync(HttpClient client, string title)
    {
        using var content = new StringContent(JsonSerializer.Serialize(new { title }), Encoding.UTF8, "application/json");
        using var resp = await client.PostAsync("chats", content);
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        return doc.RootElement.GetProperty("chatSession").GetProperty("id").GetString()!;
    }

    private static async Task UploadDocumentAsync(HttpClient client, string chatId, string filePath, string mediaType)
    {
        using var form = new MultipartFormDataContent();
        byte[] bytes = await File.ReadAllBytesAsync(filePath);
        using var fileContent = new ByteArrayContent(bytes);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue(mediaType);
        form.Add(fileContent, "formFiles", Path.GetFileName(filePath));

        using var resp = await client.PostAsync($"chats/{chatId}/documents", form);
        resp.EnsureSuccessStatusCode();
    }

    private static async Task<(string Reply, long LatencyMs)> AskAsync(HttpClient client, string chatId, string question)
    {
        var payload = new
        {
            input = question,
            variables = new[]
            {
                new { key = "chatId", value = chatId },
                new { key = "messageType", value = "0" }
            }
        };

        var sw = Stopwatch.StartNew();
        using var content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
        using var resp = await client.PostAsync($"chats/{chatId}/messages", content);
        sw.Stop();
        resp.EnsureSuccessStatusCode();

        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        string reply = doc.RootElement.GetProperty("value").GetString() ?? string.Empty;
        return (reply, sw.ElapsedMilliseconds);
    }
}
