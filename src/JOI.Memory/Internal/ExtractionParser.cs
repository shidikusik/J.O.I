using System.Text.Json;
using JOI.Core.Models;

namespace JOI.Memory.Internal;

/// <summary>Tolerant parser for the extractor's JSON output.</summary>
internal static class ExtractionParser
{
    public sealed record ParsedItem(string Category, string Subject, string Content, int Importance);

    public static IReadOnlyList<ParsedItem> Parse(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return Array.Empty<ParsedItem>();
        var json = ExtractJson(raw);
        if (json is null) return Array.Empty<ParsedItem>();

        var result = new List<ParsedItem>();
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind == JsonValueKind.Object)
            {
                // Some models wrap the array: {"memories":[...]}
                if (root.TryGetProperty("memories", out var arr) && arr.ValueKind == JsonValueKind.Array)
                {
                    ParseArray(arr, result);
                }
                else if (root.TryGetProperty("items", out var arr2) && arr2.ValueKind == JsonValueKind.Array)
                {
                    ParseArray(arr2, result);
                }
            }
            else if (root.ValueKind == JsonValueKind.Array)
            {
                ParseArray(root, result);
            }
        }
        catch (JsonException)
        {
            return Array.Empty<ParsedItem>();
        }
        return result;
    }

    private const int MaxItems = 6;

    private static void ParseArray(JsonElement array, List<ParsedItem> result)
    {
        foreach (var el in array.EnumerateArray())
        {
            if (result.Count >= MaxItems) break;
            if (el.ValueKind != JsonValueKind.Object) continue;
            var content = el.TryGetProperty("content", out var c) ? c.GetString() : null;
            if (string.IsNullOrWhiteSpace(content)) continue;

            var subject = el.TryGetProperty("subject", out var s) ? s.GetString() ?? string.Empty : string.Empty;
            var category = el.TryGetProperty("category", out var cat) ? cat.GetString() : null;
            if (!MemoryCategory.IsValid(category)) category = MemoryCategory.Fact;

            var importance = 5;
            if (el.TryGetProperty("importance", out var imp))
            {
                if (imp.ValueKind == JsonValueKind.Number && imp.TryGetInt32(out var n)) importance = n;
                else if (imp.ValueKind == JsonValueKind.String && int.TryParse(imp.GetString(), out var ns)) importance = ns;
            }

            result.Add(new ParsedItem(
                category!.Trim().ToLowerInvariant(),
                subject.Trim(),
                content.Trim(),
                Math.Clamp(importance, 1, 10)));
        }
    }

    /// <summary>Strips code fences and finds the first JSON array/object in the text.</summary>
    internal static string? ExtractJson(string raw)
    {
        var text = raw.Trim();

        // ```json ... ```
        if (text.StartsWith("```", StringComparison.Ordinal))
        {
            var firstNl = text.IndexOf('\n');
            var lastFence = text.LastIndexOf("```", StringComparison.Ordinal);
            if (firstNl > 0 && lastFence > firstNl)
            {
                text = text[(firstNl + 1)..lastFence].Trim();
            }
        }

        var start = text.IndexOfAny(['[', '{']);
        if (start < 0) return null;
        var end = text.LastIndexOfAny([']', '}']);
        if (end <= start) return null;
        return text[start..(end + 1)];
    }
}
