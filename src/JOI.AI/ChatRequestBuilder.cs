using JOI.Core.Models;
using JOI.Core.Personality;
using JOI.Core.Util;

namespace JOI.AI;

/// <summary>
/// Assembles the chat completion payload:
/// system prompt (personality + memories + relationship + summary) → recent history → new user message,
/// while staying inside the model's context budget.
/// </summary>
public sealed class ChatRequestBuilder
{
    private readonly NimOptions _options;

    public ChatRequestBuilder(NimOptions options)
    {
        _options = options;
    }

    /// <summary>Kept for tests / callers that want to adjust limits.</summary>
    public int ContextTokenLimit => _options.ContextTokenLimit;

    public ChatCompletionRequest Build(
        string systemPrompt,
        IReadOnlyList<ChatMessage> history,
        string newMessage)
    {
        var systemTokens = TokenEstimator.Estimate(systemPrompt);
        var messageTokens = TokenEstimator.Estimate(newMessage);
        var budget = _options.ContextTokenLimit - systemTokens - messageTokens - 4; // 4 = chat framing slack

        if (budget < 256)
        {
            // Extremely long system prompt — keep at least a small tail of history.
            budget = 256;
        }

        var selected = SelectRecent(history, budget);

        var messages = new List<RequestMessage>
        {
            RequestMessage.System(systemPrompt)
        };

        foreach (var m in selected)
        {
            if (m.Role == Role.User)
            {
                messages.Add(RequestMessage.User(m.Content));
            }
            else if (m.Role == Role.Assistant)
            {
                messages.Add(RequestMessage.Assistant(m.Content));
            }
        }

        messages.Add(RequestMessage.User(newMessage));

        return new ChatCompletionRequest
        {
            Model = _options.ModelId,
            Messages = messages,
            MaxTokens = _options.MaxCompletionTokens,
            Stream = true,
            Temperature = 0.85,
            TopP = 0.95
        };
    }

    /// <summary>
    /// Picks the newest messages that fit into <paramref name="tokenBudget"/>.
    /// Always keeps conversation turn pairs coherent: never starts with an assistant
    /// message when a preceding user message was dropped.
    /// </summary>
    internal static IReadOnlyList<ChatMessage> SelectRecent(IReadOnlyList<ChatMessage> history, int tokenBudget)
    {
        if (history.Count == 0 || tokenBudget <= 0) return Array.Empty<ChatMessage>();

        var chosen = new List<ChatMessage>();
        var used = 0;
        for (var i = history.Count - 1; i >= 0; i--)
        {
            var m = history[i];
            if (m.Role == Role.System) continue;
            var cost = m.TokenEstimate > 0 ? m.TokenEstimate : TokenEstimator.Estimate(m.Content);
            if (used + cost > tokenBudget && chosen.Count > 0) break;
            chosen.Add(m);
            used += cost;
        }
        chosen.Reverse();

        // Drop a leading orphan assistant message.
        while (chosen.Count > 0 && chosen[0].Role == Role.Assistant)
        {
            chosen.RemoveAt(0);
        }
        return chosen;
    }
}
