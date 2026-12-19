using JOI.Infrastructure.Security;
using JOI.TestKit;

namespace JOI.UnitTests;

public sealed class ApiKeyProtectorTests
{
    [Test]
    public void Roundtrip_preserves_key()
    {
        const string key = "nvapi-abc123-DEF_456";
        var stored = ApiKeyProtector.Protect(key);
        Assert.False(string.IsNullOrEmpty(stored));
        Assert.False(stored.Contains(key, StringComparison.Ordinal), "plain key not visible in stored form");
        Assert.Equal(key, ApiKeyProtector.Unprotect(stored));
    }

    [Test]
    public void Empty_key_stays_empty()
    {
        Assert.Equal("", ApiKeyProtector.Protect(""));
        Assert.Equal("", ApiKeyProtector.Unprotect(""));
    }

    [Test]
    public void Different_keys_produce_different_storage()
    {
        Assert.False(
            ApiKeyProtector.Protect("key-one") == ApiKeyProtector.Protect("key-two"),
            "distinct ciphertexts");
    }
}
