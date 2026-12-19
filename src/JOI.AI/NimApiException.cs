namespace JOI.AI;

/// <summary>Classification of an NVIDIA NIM API failure.</summary>
public enum NimErrorKind
{
    Network,
    Timeout,
    Unauthorized,
    RateLimited,
    Server,
    InvalidResponse,
    Cancelled,
    NotConfigured
}

/// <summary>Error raised by <see cref="NimChatClient"/>.</summary>
public sealed class NimApiException : Exception
{
    public NimErrorKind Kind { get; }
    public int? StatusCode { get; }

    public NimApiException(NimErrorKind kind, string message, int? statusCode = null, Exception? inner = null)
        : base(message, inner)
    {
        Kind = kind;
        StatusCode = statusCode;
    }

    /// <summary>True when retrying the same request may succeed.</summary>
    public bool IsTransient => Kind is NimErrorKind.Network or NimErrorKind.Timeout or NimErrorKind.RateLimited or NimErrorKind.Server;

    /// <summary>Human-readable, user-facing explanation (RU/EN agnostic short text).</summary>
    public string UserMessage => Kind switch
    {
        NimErrorKind.NotConfigured => "NVIDIA API key is not configured. Open Settings and add your key.",
        NimErrorKind.Unauthorized => "NVIDIA API rejected the key. Check it in Settings.",
        NimErrorKind.RateLimited => "NVIDIA API rate limit hit. Waiting a moment and retrying…",
        NimErrorKind.Timeout => "The model took too long to answer. Try again.",
        NimErrorKind.Network => "Cannot reach the NVIDIA API. Check your internet connection.",
        NimErrorKind.Server => "NVIDIA API returned an error. Try again shortly.",
        NimErrorKind.InvalidResponse => "Unexpected response from the model service.",
        NimErrorKind.Cancelled => "Generation stopped.",
        _ => "Request failed."
    };
}
