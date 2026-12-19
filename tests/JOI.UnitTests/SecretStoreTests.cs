using JOI.Data;
using JOI.Infrastructure.Security;
using JOI.TestKit;

namespace JOI.UnitTests;

public sealed class SecretStoreTests
{
    [Test]
    public async Task Roundtrip_through_settings()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"joi-secret-{Guid.NewGuid():N}.db");
        await using var db = new JoiDatabase(dbPath);
        var settings = new SqliteSettingsStore(db);
        var secrets = new SecretStore(settings);

        Assert.True(await secrets.GetAsync("nim") is null, "missing secret is null");
        await secrets.SetAsync("nim", "nvapi-secret-value");
        var loaded = await secrets.GetAsync("nim");
        Assert.Equal("nvapi-secret-value", loaded);

        // On disk the value must not appear in plain text.
        var all = await settings.GetAllAsync();
        var stored = all.First(kv => kv.Key == "secret:nim").Value;
        Assert.False(stored.Contains("nvapi-secret-value", StringComparison.Ordinal), "plaintext on disk");

        await secrets.DeleteAsync("nim");
        Assert.True(await secrets.GetAsync("nim") is null, "deleted");
        File.Delete(dbPath);
    }
}
