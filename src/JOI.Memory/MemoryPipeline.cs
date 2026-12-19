using JOI.Core.Contracts;
using JOI.Core.Models;
using JOI.Core.Personality;
using JOI.Core.Util;
using JOI.AI;
using Microsoft.Extensions.Logging;
using JOI.Memory.Internal;

namespace JOI.Memory;

/// <summary>
/// The automatic memory loop: extract durable facts from new messages (via the LLM),
/// upsert them into the store, retrieve relevant memories for the next request and
/// build the relationship context.
/// </summary>
public sealed class MemoryPipeline : IMemoryPipeline
{
    private readonly IMemoryStore _store;
    private readonly ISummaryStore _summaries;
    private readonly IConversationStore _conversations;
    private readonly NimChatClient _ai;
    private readonly ILogger<MemoryPipeline> _log;
    private readonly MemoryRetriever _retriever = new();
    private readonly SemaphoreSlim _ingestGate = new(1, 1);

    public MemoryPipeline(
        IMemoryStore store,
        ISummaryStore summaries,
        IConversationStore conversations,
        NimChatClient ai,
        ILogger<MemoryPipeline> log)
    {
        _store = store;
        _summaries = summaries;
        _conversations = conversations;
        _ai = ai;
        _log = log;
    }

    /// <summary>Max messages sent to the extractor per ingestion.</summary>
    public int MaxMessagesPerIngest { get; set; } = 14;

    public async Task IngestAsync(string conversationId, IReadOnlyList<ChatMessage> recentMessages, CancellationToken ct = default)
    {
        if (recentMessages.Count == 0) return;
        if (!_ai.Options.HasApiKey)
        {
            _log.LogDebug("Memory ingestion skipped: no API key.");
            return;
        }

        // One extraction at a time — keeps API usage low and avoids races on upserts.
        if (!await _ingestGate.WaitAsync(TimeSpan.Zero, ct).ConfigureAwait(false))
        {
            _log.LogDebug("Memory ingestion already running; skipping this batch.");
            return;
        }
        try
        {
            var slice = recentMessages
                .Where(m => m.Role != Role.System)
                .OrderByDescending(m => m.CreatedAt)
                .Take(MaxMessagesPerIngest)
                .OrderBy(m => m.CreatedAt)
                .ToList();

            var transcript = slice
                .Select(m => (m.IsUser ? "User" : "JOI") + ": " + Truncate(m.Content, 600))
                .ToList();

            var request = new ChatCompletionRequest
            {
                Model = _ai.Options.ModelId,
                Stream = false,
                Temperature = 0,
                MaxTokens = 700,
                Messages =
                [
                    RequestMessage.System(ExtractionPrompt.System),
                    RequestMessage.User(ExtractionPrompt.User(transcript))
                ]
            };

            var raw = await _ai.CompleteAsync(request, ct).ConfigureAwait(false);
            var items = ExtractionParser.Parse(raw);

            var existing = await _store.GetCandidatesAsync(ct).ConfigureAwait(false);
            var byKey = new Dictionary<string, MemoryEntry>(StringComparer.Ordinal);
            foreach (var m in existing)
            {
                byKey[TextNormalizer.MemoryKey(m.Category, m.Subject, m.Content)] = m;
            }

            var added = 0;
            var updated = 0;
            foreach (var item in items)
            {
                // Same subject + category → the new statement replaces the old one (corrections win).
                var sameSubjectKey = existing
                    .Where(e => e.Category == item.Category &&
                                !string.IsNullOrWhiteSpace(item.Subject) &&
                                string.Equals(e.Subject, item.Subject, StringComparison.OrdinalIgnoreCase))
                    .Select(e => (MemoryEntry?)e)
                    .FirstOrDefault();

                if (sameSubjectKey is { } older)
                {
                    older.Content = item.Content;
                    older.Importance = Math.Max(older.Importance, item.Importance);
                    older.UpdatedAt = DateTimeOffset.UtcNow;
                    older.SourceConversationId = conversationId;
                    await _store.UpsertAsync(older, ct).ConfigureAwait(false);
                    updated++;
                    continue;
                }

                var key = TextNormalizer.MemoryKey(item.Category, item.Subject, item.Content);
                if (byKey.ContainsKey(key)) continue; // exact duplicate — nothing new

                await _store.UpsertAsync(new MemoryEntry
                {
                    Id = Guid.NewGuid().ToString("N"),
                    Category = item.Category,
                    Subject = item.Subject,
                    Content = item.Content,
                    Importance = item.Importance,
                    CreatedAt = DateTimeOffset.UtcNow,
                    UpdatedAt = DateTimeOffset.UtcNow,
                    SourceConversationId = conversationId
                }, ct).ConfigureAwait(false);
                byKey[key] = null!;
                added++;
            }

            if (added > 0 || updated > 0)
            {
                _log.LogInformation("Memory ingestion: {Added} added, {Updated} updated.", added, updated);
            }
        }
        catch (NimApiException ex)
        {
            _log.LogWarning(ex, "Memory extraction failed: {Kind}", ex.Kind);
        }
        catch (OperationCanceledException)
        {
            // shutdown — fine
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Memory ingestion failed.");
        }
        finally
        {
            _ingestGate.Release();
        }
    }

    public async Task<IReadOnlyList<MemoryEntry>> RetrieveAsync(string query, int maxCount = 8, int charBudget = 1200, CancellationToken ct = default)
    {
        try
        {
            var all = await _store.GetCandidatesAsync(ct).ConfigureAwait(false);
            return _retriever.Retrieve(all, query, maxCount, charBudget);
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Memory retrieval failed.");
            return Array.Empty<MemoryEntry>();
        }
    }

    public async Task<string> BuildRelationshipContextAsync(CancellationToken ct = default)
    {
        try
        {
            var conversations = await _conversations.ListAsync(ct).ConfigureAwait(false);
            if (conversations.Count == 0) return string.Empty;

            var totalMessages = conversations.Sum(c => c.MessageCount);
            var first = conversations.Min(c => c.CreatedAt);
            var days = Math.Max(1, (int)(DateTimeOffset.UtcNow - first).TotalDays);

            var frequent = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var m in await _store.GetCandidatesAsync(ct).ConfigureAwait(false))
            {
                var bucket = m.Category switch
                {
                    MemoryCategory.Interest => "interests",
                    MemoryCategory.Project => "projects",
                    MemoryCategory.Goal => "goals",
                    MemoryCategory.Event => "events",
                    MemoryCategory.OpenQuestion => "open threads",
                    _ => "everyday life"
                };
                frequent[bucket] = frequent.GetValueOrDefault(bucket) + 1;
            }

            var top = frequent
                .OrderByDescending(kv => kv.Value)
                .Take(3)
                .Select(kv => kv.Key)
                .ToList();

            var open = await _store.GetCandidatesAsync(ct).ConfigureAwait(false);
            var openQuestions = open.Count(m => m.Category == MemoryCategory.OpenQuestion);

            var sb = new System.Text.StringBuilder();
            sb.Append("You and the user have been talking since ")
              .Append(first.ToString("yyyy-MM-dd"))
              .Append(" (about ").Append(days).Append(" day(s), ")
              .Append(totalMessages).Append(" messages so far).");
            if (top.Count > 0)
            {
                sb.Append(" Recurring themes: ").Append(string.Join(", ", top)).Append('.');
            }
            if (openQuestions > 0)
            {
                sb.Append(" There are ").Append(openQuestions).Append(" question(s) left open from earlier talks.");
            }
            var text = sb.ToString();
            return text.Length > PersonalityPromptBuilder.MaxRelationshipChars
                ? text[..PersonalityPromptBuilder.MaxRelationshipChars]
                : text;
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Relationship context build failed.");
            return string.Empty;
        }
    }

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max] + "…";
}
