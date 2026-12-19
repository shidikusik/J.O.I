using JOI.Core.Models;

namespace JOI.Core.Contracts;

/// <summary>Persistence for long-term memories.</summary>
public interface IMemoryStore
{
    /// <summary>Inserts a new memory or updates an existing one when subject+category match.</summary>
    Task UpsertAsync(MemoryEntry entry, CancellationToken ct = default);

    Task<IReadOnlyList<MemoryEntry>> GetAllAsync(CancellationToken ct = default);

    /// <summary>Candidate memories for retrieval (not deleted).</summary>
    Task<IReadOnlyList<MemoryEntry>> GetCandidatesAsync(CancellationToken ct = default);

    Task DeleteAsync(string memoryId, CancellationToken ct = default);
    Task ClearAsync(CancellationToken ct = default);
    Task<int> CountAsync(CancellationToken ct = default);
}
