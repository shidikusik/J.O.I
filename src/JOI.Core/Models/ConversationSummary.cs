namespace JOI.Core.Models;

/// <summary>Compact summary of a conversation used to restore context cheaply.</summary>
public sealed class ConversationSummary
{
    public string ConversationId { get; set; } = string.Empty;
    public string Summary { get; set; } = string.Empty;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public int TokenEstimate { get; set; }
}
