using System.Runtime.CompilerServices;
using System.Text;
using JOI.AI;
using JOI.Core.Contracts;
using JOI.Core.Models;
using JOI.Core.Personality;
using JOI.Core.Util;
using JOI.Memory;
using Microsoft.Extensions.Logging;

namespace JOI.Infrastructure.Services;

/// <summary>
/// Orchestrates one reply: gathers long-term context (memories, relationship,
/// summary), builds the request, streams the model, persists messages and
/// triggers post-turn work (summary refresh + memory extraction).
/// </summary>
public sealed class ChatEngine : IChatEngine
{
    private readonly IConversationStore _conversations;
    private readonly IMemoryPipeline _memory;
    private readonly ConversationSummarizer _summarizer;
    private readonly NimChatClient _ai;
    private readonly ChatRequestBuilder _requestBuilder;
    private readonly PersonalityPromptBuilder _prompts;
    private readonly ILogger<ChatEngine> _log;

    private readonly object _gate = new();
    private CancellationTokenSource? _streamCts;

    public ChatEngine(
        IConversationStore conversations,
        IMemoryPipeline memory,
        ConversationSummarizer summarizer,
        NimChatClient ai,
        ChatRequestBuilder requestBuilder,
        PersonalityPromptBuilder prompts,
        ILogger<ChatEngine> log)
    {
        _conversations = conversations;
        _memory = memory;
        _summarizer = summarizer;
        _ai = ai;
        _requestBuilder = requestBuilder;
        _prompts = prompts;
        _log = log;
    }

    public IAsyncEnumerable<string> StreamReplyAsync(
        string conversationId,
        string userMessage,
        IProgress<string>? deltaProgress = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(conversationId))
            throw new ArgumentException("Conversation id is required.", nameof(conversationId));
        if (string.IsNullOrWhiteSpace(userMessage))
            throw new ArgumentException("Message text is required.", nameof(userMessage));

        return StreamCoreAsync(conversationId, userMessage.Trim(), deltaProgress, ct);
    }

    private async IAsyncEnumerable<string> StreamCoreAsync(
        string conversationId,
        string userMessage,
        IProgress<string>? deltaProgress,
        [EnumeratorCancellation] CancellationToken ct)
    {
        // One in-flight generation at a time; Stop() cancels the previous one.
        CancellationTokenSource linked;
        lock (_gate)
        {
            _streamCts?.Cancel();
            _streamCts?.Dispose();
            _streamCts = new CancellationTokenSource();
            linked = CancellationTokenSource.CreateLinkedTokenSource(ct, _streamCts.Token);
        }

        var token = linked.Token;
        var assistantBuilder = new StringBuilder();
        var completed = false;

        try
        {
            // 1) Context: history BEFORE the new message (the builder appends it).
            var history = await _conversations.GetMessagesAsync(conversationId, token).ConfigureAwait(false);

            // 2) Persist the user message.
            var userMsg = ChatMessage.User(conversationId, userMessage);
            userMsg.TokenEstimate = TokenEstimator.Estimate(userMessage);
            await _conversations.AddMessageAsync(userMsg, token).ConfigureAwait(false);

            // 3) Long-term context for the system prompt.
            var memories = await _memory.RetrieveAsync(userMessage, maxCount: 8, charBudget: 900, token).ConfigureAwait(false);
            var relationship = await _memory.BuildRelationshipContextAsync(token).ConfigureAwait(false);
            var summary = await _summarizer.GetSummaryAsync(conversationId, token).ConfigureAwait(false);
            var systemPrompt = _prompts.Build(memories, relationship, summary);

            // 4) Stream the reply.
            var request = _requestBuilder.Build(systemPrompt, history, userMessage);
            _log.LogInformation("Stream start conv={Conv} model={Model} history={Count}",
                conversationId, request.Model, history.Count);

            await foreach (var delta in _ai.StreamChatAsync(request, token).ConfigureAwait(false))
            {
                assistantBuilder.Append(delta);
                deltaProgress?.Report(delta);
                yield return delta;
            }

            completed = true;
        }
        finally
        {
            // Persist whatever text arrived (partial text after Stop() is kept).
            var assistantText = assistantBuilder.ToString();
            if (assistantText.Length > 0)
            {
                try
                {
                    var assistantMsg = ChatMessage.Assistant(conversationId, assistantText);
                    assistantMsg.TokenEstimate = TokenEstimator.Estimate(assistantText);
                    await _conversations.AddMessageAsync(assistantMsg, CancellationToken.None).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    _log.LogError(ex, "Failed to persist assistant message for conv={Conv}", conversationId);
                }
            }

            if (completed)
            {
                await RunPostTurnAsync(conversationId, CancellationToken.None).ConfigureAwait(false);
            }

            lock (_gate)
            {
                if (ReferenceEquals(_streamCts, linked))
                {
                    _streamCts = null;
                }
            }
            linked.Dispose();
        }
    }

    /// <summary>Background work after a complete reply: summary refresh + memory extraction.</summary>
    private async Task RunPostTurnAsync(string conversationId, CancellationToken ct)
    {
        try
        {
            var recent = await _conversations.GetMessagesAsync(conversationId, ct).ConfigureAwait(false);
            var tail = recent.Skip(Math.Max(0, recent.Count - 16)).ToList();

            await _summarizer.RefreshIfNeededAsync(conversationId, ct).ConfigureAwait(false);
            await _memory.IngestAsync(conversationId, tail, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Shutdown — fine.
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "Post-turn processing failed for conv={Conv}", conversationId);
        }
    }

    public void Stop()
    {
        lock (_gate)
        {
            _streamCts?.Cancel();
        }
    }
}
