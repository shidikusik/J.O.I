namespace JOI.AI;

/// <summary>NVIDIA NIM connection settings.</summary>
public sealed class NimOptions
{
    public const string DefaultBaseUrl = "https://integrate.api.nvidia.com/v1";
    public const string DefaultModelId = "meta/llama-3.1-70b-instruct";

    public string BaseUrl { get; set; } = DefaultBaseUrl;
    public string ApiKey { get; set; } = string.Empty;
    public string ModelId { get; set; } = DefaultModelId;

    /// <summary>Per-request timeout. Streaming uses this as the idle-read timeout.</summary>
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(120);

    /// <summary>Max retry attempts for transient failures (network, 429, 5xx).</summary>
    public int MaxRetries { get; set; } = 3;

    /// <summary>Upper bound for a single request's context, in estimated tokens.</summary>
    public int ContextTokenLimit { get; set; } = 12000;

    /// <summary>Max tokens to request for a single completion.</summary>
    public int MaxCompletionTokens { get; set; } = 2048;

    public bool HasApiKey => !string.IsNullOrWhiteSpace(ApiKey);
}
