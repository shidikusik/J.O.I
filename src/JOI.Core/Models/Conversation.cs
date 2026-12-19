namespace JOI.Core.Models;

/// <summary>A persistent chat session.</summary>
public sealed class Conversation
{
    public string Id { get; set; } = string.Empty;
    public string Title { get; set; } = "New conversation";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? LastMessageAt { get; set; }
    public int MessageCount { get; set; }

    public static Conversation Create(string? title = null) =>
        new() { Id = Guid.NewGuid().ToString("N"), Title = string.IsNullOrWhiteSpace(title) ? "New conversation" : title.Trim() };
}
