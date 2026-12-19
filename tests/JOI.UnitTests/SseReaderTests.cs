using JOI.AI.Internal;
using JOI.TestKit;

namespace JOI.UnitTests;

public sealed class SseReaderTests
{
    [Test]
    public void Extracts_data_payloads_in_order()
    {
        var r = new SseReader();
        var chunks = r.Feed("data: {\"a\":1}\n\ndata: {\"b\":2}\n\n");
        Assert.Equal(2, chunks.Count);
        Assert.Equal("{\"a\":1}", chunks[0]);
        Assert.Equal("{\"b\":2}", chunks[1]);
    }

    [Test]
    public void Handles_split_chunks()
    {
        var r = new SseReader();
        Assert.Equal(0, r.Feed("data: {\"par").Count);
        Assert.Equal(0, r.Feed("tial\":true").Count);
        var done = r.Feed("}\n\n");
        Assert.Equal(1, done.Count);
        Assert.Equal("{\"partial\":true}", done[0]);
    }

    [Test]
    public void Done_marker_passes_through_for_the_client_to_filter()
    {
        var r = new SseReader();
        var chunks = r.Feed("data: hello\n\ndata: [DONE]\n\n");
        Assert.Equal(2, chunks.Count);
        Assert.Equal("hello", chunks[0]);
        Assert.Equal("[DONE]", chunks[1]);
    }

    [Test]
    public void Handles_crlf_line_endings()
    {
        var r = new SseReader();
        var chunks = r.Feed("data: one\r\n\r\ndata: two\r\n\r\n");
        Assert.Equal(2, chunks.Count);
        Assert.Equal("one", chunks[0]);
        Assert.Equal("two", chunks[1]);
    }

    [Test]
    public void Ignores_comment_lines()
    {
        var r = new SseReader();
        var chunks = r.Feed(": keep-alive\ndata: real\n\n");
        Assert.Equal(1, chunks.Count);
        Assert.Equal("real", chunks[0]);
    }
}
