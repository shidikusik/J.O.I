using JOI.Core.Contracts;

namespace JOI.Infrastructure.Security;

/// <summary>
/// Persists secrets (e.g. the NIM API key) in the settings table, protected
/// with <see cref="ApiKeyProtector"/> (DPAPI on Windows). The plain value never
/// touches disk unencrypted on the supported platform.
/// </summary>
public sealed class SecretStore : ISecretStore
{
    private const string Prefix = "secret:";

    private readonly ISettingsStore _settings;

    public SecretStore(ISettingsStore settings) => _settings = settings;

    public async Task<string?> GetAsync(string name, CancellationToken ct = default)
    {
        var stored = await _settings.GetAsync(Prefix + name, ct).ConfigureAwait(false);
        if (string.IsNullOrEmpty(stored)) return null;
        try
        {
            return ApiKeyProtector.Unprotect(stored);
        }
        catch
        {
            return null; // Corrupted or foreign-protected value → treat as missing.
        }
    }

    public async Task SetAsync(string name, string value, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(value))
        {
            await DeleteAsync(name, ct).ConfigureAwait(false);
            return;
        }
        await _settings.SetAsync(Prefix + name, ApiKeyProtector.Protect(value), ct).ConfigureAwait(false);
    }

    public Task DeleteAsync(string name, CancellationToken ct = default) =>
        _settings.RemoveAsync(Prefix + name, ct);
}
