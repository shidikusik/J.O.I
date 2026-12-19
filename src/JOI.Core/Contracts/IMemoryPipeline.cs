using JOI.Core.Models;

namespace JOI.Core.Contracts;

/// <summary>
/// Automatic long-term memory: extracts facts from conversations and
/// retrieves the relevant subset for the next request.
/// </summary>
public interface IMemoryPipeline
{
    /// <summary>Analyzes recent messages and persists important facts (fire-and-forget safe).</summary>
    Task IngestAsync(string conversationId, IReadOnlyList<ChatMessage> recentMessages, CancellationToken ct = default);

    /// <summary>Returns memories relevant to the query within a character budget.</summary>
    Task<IReadOnlyList<MemoryEntry>> RetrieveAsync(string query, int maxCount = 8, int charBudget = 1200, CancellationToken ct = default);

    /// <summary>Short natural-language description of the relationship so far.</summary>
    Task<string> BuildRelationshipContextAsync(CancellationToken ct = default);
}
