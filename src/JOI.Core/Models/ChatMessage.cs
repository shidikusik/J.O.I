namespace JOI.Core.Models;

/// <summary>A single message inside a conversation.</summary>
public sealed class ChatMessage
{
    public string Id { get; set; } = string.Empty;
    public string ConversationId { get; set; } = string.Empty;
    public Role Role { get; set; }
    public string Content { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>Estimated token count used for context budgeting.</summary>
    public int TokenEstimate { get; set; }

    public bool IsUser => Role == Role.User;

    public static ChatMessage User(string conversationId, string content) =>
        new() { Id = Guid.NewGuid().ToString("N"), ConversationId = conversationId, Role = Role.User, Content = content, CreatedAt = DateTimeOffset.UtcNow };

    public static ChatMessage Assistant(string conversationId, string content) =>
        new() { Id = Guid.NewGuid().ToString("N"), ConversationId = conversationId, Role = Role.Assistant, Content = content, CreatedAt = DateTimeOffset.UtcNow };
}
