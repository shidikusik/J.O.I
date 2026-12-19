using System.Text;

namespace JOI.AI.Internal;

/// <summary>
/// Incremental Server-Sent Events parser for OpenAI-style streaming.
/// Feed arbitrary string chunks; it yields complete <c>data:</c> payloads.
/// </summary>
public sealed class SseReader
{
    private readonly StringBuilder _buffer = new();

    /// <summary>Feeds a chunk and returns all complete payloads extracted from it.</summary>
    public IReadOnlyList<string> Feed(string chunk)
    {
        if (string.IsNullOrEmpty(chunk)) return Array.Empty<string>();
        _buffer.Append(chunk);

        var results = new List<string>();
        while (true)
        {
            var text = _buffer.ToString();
            var idx = IndexOfLineBreak(text);
            if (idx.LineBreakStart < 0) break;

            var line = text[..idx.LineBreakStart];
            _buffer.Remove(0, idx.Consumed);

            if (line.Length == 0) continue; // event boundary

            // SSE: ignore comments and event names, only data matters here.
            if (line.StartsWith(":", StringComparison.Ordinal)) continue;
            if (line.StartsWith("event:", StringComparison.OrdinalIgnoreCase)) continue;

            if (line.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            {
                var payload = line[5..];
                if (payload.StartsWith(' ')) payload = payload[1..];
                results.Add(payload);
            }
            // other fields (id:, retry:) are ignored
        }
        return results;
    }

    /// <summary>Returns leftover bytes (incomplete line) — useful for tests.</summary>
    public string Flush()
    {
        var rest = _buffer.ToString();
        _buffer.Clear();
        return rest;
    }

    private readonly record struct BreakIndex(int LineBreakStart, int Consumed);

    private static BreakIndex IndexOfLineBreak(string text)
    {
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '\n')
            {
                var start = i;
                if (start > 0 && text[start - 1] == '\r') start--;
                return new BreakIndex(start, i + 1);
            }
            if (text[i] == '\r')
            {
                var consumed = i + 1;
                if (i + 1 < text.Length && text[i + 1] == '\n') consumed = i + 2;
                return new BreakIndex(i, consumed);
            }
        }
        return new BreakIndex(-1, 0);
    }
}
