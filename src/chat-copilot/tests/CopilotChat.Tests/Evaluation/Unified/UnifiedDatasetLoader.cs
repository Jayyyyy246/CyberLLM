// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System;
using System.IO;
using System.Text.Json;

namespace CopilotChat.Tests.Evaluation.Unified;

/// <summary>
/// Loads and validates versioned JSON evaluation datasets without modifying source files.
/// </summary>
public static class UnifiedDatasetLoader
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public static string GetDatasetsDirectory()
    {
        return Path.Combine(AppContext.BaseDirectory, "Evaluation", "Datasets");
    }

    public static T Load<T>(string fileName) where T : class
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            throw new ArgumentException("Dataset file name must not be empty.", nameof(fileName));
        }

        string fullPath = Path.Combine(GetDatasetsDirectory(), fileName);
        if (!File.Exists(fullPath))
        {
            throw new FileNotFoundException($"Evaluation dataset file not found: {fileName}", fullPath);
        }

        string json = File.ReadAllText(fullPath);
        if (string.IsNullOrWhiteSpace(json))
        {
            throw new InvalidOperationException($"Evaluation dataset file '{fileName}' is empty.");
        }

        T? parsed = JsonSerializer.Deserialize<T>(json, JsonOptions);
        if (parsed is null)
        {
            throw new InvalidOperationException($"Failed to deserialize evaluation dataset '{fileName}'.");
        }

        return parsed;
    }
}
