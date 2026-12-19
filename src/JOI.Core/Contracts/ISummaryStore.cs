using JOI.Core.Models;

namespace JOI.Core.Contracts;

/// <summary>Persistence for conversation summaries.</summary>
public interface ISummaryStore
{
    Task<ConversationSummary?> GetAsync(string conversationId, CancellationToken ct = default);
    Task UpsertAsync(ConversationSummary summary, CancellationToken ct = default);
    Task DeleteAsync(string conversationId, CancellationToken ct = default);
}
