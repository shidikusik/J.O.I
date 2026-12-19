using JOI.Core.Contracts;
using JOI.Core.Models;
using JOI.AI;
using Microsoft.Extensions.Logging;

namespace JOI.Memory;

/// <summary>
/// Keeps a short rolling summary of long conversations so old context fits
/// into the request budget without resending every message.
/// </summary>
public sealed class ConversationSummarizer
{
    /// <summary>Messages after which a summary is refreshed.</summary>
    public const int SummaryThresholdMessages = 24;

    private readonly ISummaryStore _summaries;
    private readonly IConversationStore _conversations;
    private readonly NimChatClient _ai;
    private readonly ILogger<ConversationSummarizer> _log;

    public ConversationSummarizer(
        ISummaryStore summaries,
        IConversationStore conversations,
        NimChatClient ai,
        ILogger<ConversationSummarizer> log)
    {
        _summaries = summaries;
        _conversations = conversations;
        _ai = ai;
        _log = log;
    }

    /// <summary>Refreshes the summary if the conversation is long enough. Safe to call often.</summary>
    public async Task RefreshIfNeededAsync(string conversationId, CancellationToken ct = default)
    {
        try
        {
            var messages = await _conversations.GetMessagesAsync(conversationId, ct).ConfigureAwait(false);
            if (messages.Count < SummaryThresholdMessages) return;

            var transcript = string.Join("\n", messages
                .TakeLast(60)
                .Select(m => (m.IsUser ? "User" : "JOI") + ": " + (m.Content.Length > 400 ? m.Content[..400] + "…" : m.Content)));

            var request = new ChatCompletionRequest
            {
                Model = _ai.Options.ModelId,
                Stream = false,
                Temperature = 0.2,
                MaxTokens = 300,
                Messages =
                [
                    JOI.AI.RequestMessage.System(
                        "Summarize this conversation between a user and their AI companion JOI. " +
                        "Keep: current topic, decisions, facts mentioned, open questions, emotional tone. " +
                        "Max 120 words. Same language as the conversation. Output only the summary."),
                    JOI.AI.RequestMessage.User(transcript)
                ]
            };

            var summary = (await _ai.CompleteAsync(request, ct).ConfigureAwait(false)).Trim();
            if (string.IsNullOrWhiteSpace(summary)) return;

            await _summaries.UpsertAsync(new ConversationSummary
            {
                ConversationId = conversationId,
                Summary = summary,
                UpdatedAt = DateTimeOffset.UtcNow,
                TokenEstimate = summary.Length / 4
            }, ct).ConfigureAwait(false);
        }
        catch (NimApiException ex)
        {
            _log.LogWarning(ex, "Summarisation skipped: {Kind}", ex.Kind);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Summarisation failed.");
        }
    }

    public async Task<string?> GetSummaryAsync(string conversationId, CancellationToken ct = default)
    {
        var summary = await _summaries.GetAsync(conversationId, ct).ConfigureAwait(false);
        return summary?.Summary;
    }
}
