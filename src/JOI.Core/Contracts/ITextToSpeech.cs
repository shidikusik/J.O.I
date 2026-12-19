namespace JOI.Core.Contracts;

/// <summary>Speech synthesis for JOI's replies.</summary>
public interface ITextToSpeech : IAsyncDisposable
{
    bool IsSupported { get; }
    bool IsSpeaking { get; }

    event EventHandler? SpeakingStarted;
    event EventHandler? SpeakingFinished;
    event EventHandler<string>? ErrorOccurred;

    IReadOnlyList<VoiceInfo> GetVoices();
    Task SpeakAsync(string text, CancellationToken ct = default);
    Task StopAsync();
}

/// <summary>Available TTS voice descriptor.</summary>
public sealed record VoiceInfo(string Name, string Culture, string Gender);
