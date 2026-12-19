namespace JOI.Core.Models;

/// <summary>Visual/behavioural state of the JOI character.</summary>
public enum AvatarState
{
    /// <summary>Nothing is happening; JOI waits for the user.</summary>
    Idle,

    /// <summary>Microphone is open, JOI listens.</summary>
    Listening,

    /// <summary>An LLM request is in flight; text is being generated.</summary>
    Thinking,

    /// <summary>TTS is reading the reply aloud.</summary>
    Speaking,

    /// <summary>Local processing (memory extraction, summarisation, persistence).</summary>
    Processing,

    /// <summary>NVIDIA API is unreachable or the key is not configured.</summary>
    Disconnected
}
