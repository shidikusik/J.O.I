using JOI.Core.Models;
using JOI.TestKit;
using JOI.Memory;

namespace JOI.UnitTests;

public sealed class MemoryRetrieverTests
{
    private static MemoryEntry Mem(string content, string cat = MemoryCategory.Fact, int imp = 5, int daysOld = 0, string subject = "")
        => new()
        {
            Id = Guid.NewGuid().ToString("N"),
            Category = cat,
            Subject = subject,
            Content = content,
            Importance = imp,
            CreatedAt = DateTimeOffset.UtcNow.AddDays(-daysOld),
            UpdatedAt = DateTimeOffset.UtcNow.AddDays(-daysOld)
        };

    [Test]
    public void Keyword_match_scores_higher()
    {
        var r = new MemoryRetriever();
        var now = DateTimeOffset.UtcNow;
        var match = Mem("User owns a bicycle", imp: 3);
        var other = Mem("Works in finance", imp: 9);
        var top = r.Retrieve([match, other], "bicycle", now: now);
        Assert.True(top.Count >= 1, "results returned");
        Assert.Equal("User owns a bicycle", top[0].Content, "match ranks first");
    }

    [Test]
    public void Empty_query_browses_by_importance_and_recency()
    {
        var r = new MemoryRetriever();
        var now = DateTimeOffset.UtcNow;
        var fresh = Mem("fresh note", imp: 4, daysOld: 0);
        var old = Mem("old note", imp: 4, daysOld: 120);
        var big = Mem("important note", imp: 10, daysOld: 60);
        var top = r.Retrieve([old, fresh, big], "", now: now);
        Assert.True(top.Count >= 2, "browse returns several");
        Assert.Equal("important note", top[0].Content, "importance dominates");
    }

    [Test]
    public void Char_budget_limits_results()
    {
        var r = new MemoryRetriever();
        var now = DateTimeOffset.UtcNow;
        var entries = Enumerable.Range(1, 10).Select(i => Mem($"memory number {i} about topic {i}", imp: 9)).ToList();
        var top = r.Retrieve(entries, "topic", maxCount: 10, charBudget: 80, now: now);
        var totalChars = top.Sum(m => m.Content.Length + m.Subject.Length + 16);
        Assert.True(top.Count < 10, $"budget trimmed to {top.Count}");
        Assert.True(totalChars <= 80 + 100, $"chars {totalChars}");
    }

    [Test]
    public void Deleted_and_empty_entries_are_skipped()
    {
        var r = new MemoryRetriever();
        var deleted = Mem("gone", imp: 10);
        deleted.IsDeleted = true;
        var empty = Mem("   ", imp: 10);
        var good = Mem("still here", imp: 5);
        var top = r.Retrieve([deleted, empty, good], "", now: DateTimeOffset.UtcNow);
        Assert.Equal(1, top.Count);
        Assert.Equal("still here", top[0].Content);
    }

    [Test]
    public void Max_count_is_respected()
    {
        var r = new MemoryRetriever();
        var entries = Enumerable.Range(1, 20).Select(i => Mem($"note {i}", imp: 9)).ToList();
        var top = r.Retrieve(entries, "", maxCount: 5, charBudget: 100000, now: DateTimeOffset.UtcNow);
        Assert.Equal(5, top.Count);
    }
}
