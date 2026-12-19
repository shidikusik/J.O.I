using JOI.Core.Models;

namespace JOI.Core.Contracts;

/// <summary>Persistence for conversations and their messages.</summary>
public interface IConversationStore
{
    Task<Conversation> CreateAsync(string? title = null, CancellationToken ct = default);
    Task<Conversation?> GetAsync(string conversationId, CancellationToken ct = default);
    Task<IReadOnlyList<Conversation>> ListAsync(CancellationToken ct = default);
    Task RenameAsync(string conversationId, string title, CancellationToken ct = default);
    Task DeleteAsync(string conversationId, CancellationToken ct = default);

    Task AddMessageAsync(ChatMessage message, CancellationToken ct = default);
    Task<IReadOnlyList<ChatMessage>> GetMessagesAsync(string conversationId, CancellationToken ct = default);
    Task UpdateMessageAsync(ChatMessage message, CancellationToken ct = default);

    Task<IReadOnlyList<Conversation>> SearchAsync(string query, CancellationToken ct = default);
}
