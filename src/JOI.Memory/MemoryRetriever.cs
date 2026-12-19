using JOI.Core.Models;
using JOI.Core.Util;

namespace JOI.Memory;

/// <summary>
/// Ranks long-term memories for a query: keyword overlap + recency + importance,
/// with a hard count and character budget. Deterministic — unit-testable.
/// </summary>
public sealed class MemoryRetriever
{
    public const double RecencyHalfLifeDays = 45;

    /// <summary>Returns the best matches, best-first.</summary>
    public IReadOnlyList<MemoryEntry> Retrieve(
        IEnumerable<MemoryEntry> candidates,
        string query,
        int maxCount = 8,
        int charBudget = 1200,
        DateTimeOffset? now = null)
    {
        if (maxCount <= 0 || charBudget <= 0) return Array.Empty<MemoryEntry>();
        var timestamp = now ?? DateTimeOffset.UtcNow;
        var queryTokens = new HashSet<string>(TextNormalizer.Tokenize(query), StringComparer.Ordinal);

        var scored = new List<(MemoryEntry Entry, double Score)>();
        foreach (var m in candidates)
        {
            if (m.IsDeleted || string.IsNullOrWhiteSpace(m.Content)) continue;
            var score = Score(m, queryTokens, timestamp);
            if (score <= 0) continue;
            scored.Add((m, score));
        }

        scored.Sort((a, b) => b.Score.CompareTo(a.Score));

        var result = new List<MemoryEntry>();
        var usedChars = 0;
        foreach (var (entry, _) in scored)
        {
            if (result.Count >= maxCount) break;
            var cost = entry.Content.Length + entry.Subject.Length + 16;
            if (result.Count > 0 && usedChars + cost > charBudget) continue;
            result.Add(entry);
            usedChars += cost;
        }
        return result;
    }

    internal static double Score(MemoryEntry m, HashSet<string> queryTokens, DateTimeOffset now)
    {
        var contentTokens = new HashSet<string>(TextNormalizer.Tokenize(m.Content + " " + m.Subject), StringComparer.Ordinal);

        var overlap = 0;
        if (queryTokens.Count > 0)
        {
            foreach (var t in queryTokens)
            {
                if (contentTokens.Contains(t)) overlap++;
            }
        }

        // Keyword component (0 when the query is empty → fall back to importance/recency).
        var keyword = queryTokens.Count == 0 ? 0 : (double)overlap / Math.Max(1, Math.Min(queryTokens.Count, contentTokens.Count));

        var ageDays = Math.Max(0, (now - m.UpdatedAt).TotalDays);
        var recency = Math.Exp(-Math.Log(2) * ageDays / RecencyHalfLifeDays);

        var importance = Math.Clamp(m.Importance, 1, 10) / 10.0;

        // Strong keyword match dominates; otherwise important + fresh memories surface.
        var score = keyword * 3.0 + importance * 1.0 + recency * 0.6;

        // No overlap at all and no query → only allow score when there is no query (browse mode).
        if (queryTokens.Count > 0 && overlap == 0)
        {
            score = importance * 0.5 + recency * 0.35; // soft fallback so memories are not invisible
        }
        return score;
    }
}
