namespace JOI.Core.Models;

/// <summary>A long-term memory extracted automatically from conversations.</summary>
public sealed class MemoryEntry
{
    public string Id { get; set; } = string.Empty;

    /// <summary>One of <see cref="MemoryCategory"/> values.</summary>
    public string Category { get; set; } = MemoryCategory.Fact;

    /// <summary>Short subject/key the memory is about, e.g. "user's dog" or "project J.O.I".</summary>
    public string Subject { get; set; } = string.Empty;

    /// <summary>The fact itself, phrased as third-person knowledge about the user.</summary>
    public string Content { get; set; } = string.Empty;

    /// <summary>1 (minor detail) .. 10 (core fact about the user).</summary>
    public int Importance { get; set; } = 5;

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public string? SourceConversationId { get; set; }
    public bool IsDeleted { get; set; }

    public MemoryEntry Clone() => (MemoryEntry)MemberwiseClone();
}
