using System.Text.Json;

namespace JOI.AI;

/// <summary>Parsing helpers for the model list + manual model id validation.</summary>
public static class ModelCatalog
{
    /// <summary>Well-known NVIDIA NIM model ids offered as quick picks when /models is unavailable.</summary>
    public static readonly IReadOnlyList<string> SuggestedModels =
    [
        "meta/llama-3.1-70b-instruct",
        "meta/llama-3.3-70b-instruct",
        "mistralai/mistral-large-2-instruct",
        "qwen/qwen2.5-72b-instruct",
        "deepseek-ai/deepseek-r1",
        "nvidia/llama-3.1-nemotron-70b-instruct"
    ];

    /// <summary>Tolerant parse of a models list JSON (also accepts raw id arrays).</summary>
    public static IReadOnlyList<string> ParseModelIds(string json)
    {
        var result = new List<string>();
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind == JsonValueKind.Array)
            {
                foreach (var el in doc.RootElement.EnumerateArray())
                {
                    if (el.ValueKind == JsonValueKind.String)
                    {
                        var s = el.GetString();
                        if (!string.IsNullOrWhiteSpace(s)) result.Add(s);
                    }
                    else if (el.ValueKind == JsonValueKind.Object &&
                             el.TryGetProperty("id", out var id) &&
                             id.ValueKind == JsonValueKind.String)
                    {
                        result.Add(id.GetString()!);
                    }
                }
            }
            else if (doc.RootElement.ValueKind == JsonValueKind.Object &&
                     doc.RootElement.TryGetProperty("data", out var data) &&
                     data.ValueKind == JsonValueKind.Array)
            {
                foreach (var el in data.EnumerateArray())
                {
                    if (el.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String)
                    {
                        result.Add(id.GetString()!);
                    }
                }
            }
        }
        catch (JsonException)
        {
            // Not JSON — maybe one id per line.
            foreach (var line in json.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (line.Contains('/') || line.Contains(' ')) result.Add(line);
            }
        }
        return result;
    }

    public static bool IsValidModelId(string? modelId) =>
        !string.IsNullOrWhiteSpace(modelId) &&
        modelId.Trim().Length is > 2 and < 300 &&
        !modelId.Contains('\n') &&
        !modelId.Contains('"');
}
