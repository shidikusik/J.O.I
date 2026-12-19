using JOI.Memory.Internal;
using JOI.TestKit;

namespace JOI.UnitTests;

public sealed class ExtractionParserTests
{
    [Test]
    public void Parses_plain_json_array()
    {
        var raw = """[{"category":"preference","subject":"coffee","content":"Likes espresso","importance":7}]""";
        var items = ExtractionParser.Parse(raw);
        Assert.Equal(1, items.Count);
        Assert.Equal("preference", items[0].Category);
        Assert.Equal("Likes espresso", items[0].Content);
        Assert.Equal(7, items[0].Importance);
    }

    [Test]
    public void Parses_fenced_json()
    {
        var raw = """
        Sure, here you go:
        ```json
        [{"category":"fact","subject":"dog","content":"Has a dog","importance":9}]
        ```
        """;
        var items = ExtractionParser.Parse(raw);
        Assert.Equal(1, items.Count);
        Assert.Equal("fact", items[0].Category);
        Assert.Equal(9, items[0].Importance);
    }

    [Test]
    public void Empty_or_garbage_returns_empty_list()
    {
        Assert.Equal(0, ExtractionParser.Parse("").Count);
        Assert.Equal(0, ExtractionParser.Parse("no json here").Count);
        Assert.Equal(0, ExtractionParser.Parse("{}").Count);
    }

    [Test]
    public void Invalid_category_falls_back_to_fact()
    {
        var raw = """[{"category":"banana","subject":"","content":"x","importance":5}]""";
        var items = ExtractionParser.Parse(raw);
        Assert.Equal(1, items.Count);
        Assert.Equal("fact", items[0].Category);
    }

    [Test]
    public void Importance_is_clamped_to_1_10()
    {
        var raw = """
        [{"category":"fact","subject":"","content":"a","importance":99},
         {"category":"fact","subject":"","content":"b","importance":0}]
        """;
        var items = ExtractionParser.Parse(raw);
        Assert.Equal(2, items.Count);
        Assert.Equal(10, items[0].Importance);
        Assert.Equal(1, items[1].Importance);
    }

    [Test]
    public void Result_is_capped_at_six_items()
    {
        var itemsJson = string.Join(",", Enumerable.Range(1, 12)
            .Select(i => $"{{\"category\":\"fact\",\"subject\":\"s{i}\",\"content\":\"c{i}\",\"importance\":5}}"));
        var items = ExtractionParser.Parse($"[{itemsJson}]");
        Assert.Equal(6, items.Count);
    }
}
