using JOI.Core.Util;
using JOI.TestKit;

namespace JOI.UnitTests;

public sealed class TextNormalizerTests
{
    [Test]
    public void Tokenize_lowercases_and_splits()
    {
        var tokens = TextNormalizer.Tokenize("Hello, World! hello");
        Assert.True(tokens.Contains("hello"), "lowercased token present");
        Assert.True(tokens.Contains("world"), "punctuation stripped");
    }

    [Test]
    public void MemoryKey_is_stable_and_case_insensitive()
    {
        var a = TextNormalizer.MemoryKey("preference", "Coffee", "  Likes espresso ");
        var b = TextNormalizer.MemoryKey("preference", "coffee", "likes espresso");
        Assert.Equal(a, b, "normalized key");
    }

    [Test]
    public void NormalizeSearch_keeps_query_readable()
    {
        var n = TextNormalizer.NormalizeSearch("  My Dog!  ");
        Assert.Contains("dog", n);
    }
}
