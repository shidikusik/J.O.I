namespace JOI.Core.Contracts;

/// <summary>Stores secrets (NVIDIA API key) protected by the OS.</summary>
public interface ISecretStore
{
    Task<string?> GetAsync(string name, CancellationToken ct = default);
    Task SetAsync(string name, string value, CancellationToken ct = default);
    Task DeleteAsync(string name, CancellationToken ct = default);
}
