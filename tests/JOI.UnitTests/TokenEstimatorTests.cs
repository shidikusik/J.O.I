using JOI.Core.Util;
using JOI.TestKit;

namespace JOI.UnitTests;

public sealed class TokenEstimatorTests
{
    [Test]
    public void Empty_is_zero()
    {
        Assert.Equal(0, TokenEstimator.Estimate(null));
        Assert.Equal(0, TokenEstimator.Estimate(""));
        Assert.Equal(0, TokenEstimator.Estimate("   "));
    }

    [Test]
    public void Roughly_four_chars_per_token()
    {
        var text = new string('a', 400);
        var est = TokenEstimator.Estimate(text);
        Assert.InRange(est, 80, 130, "400 chars ≈ 100 tokens");
    }

    [Test]
    public void Longer_text_costs_more()
    {
        Assert.True(TokenEstimator.Estimate("hello world this is a longer sentence")
                    > TokenEstimator.Estimate("hello"));
    }
}
