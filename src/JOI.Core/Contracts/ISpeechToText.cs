namespace JOI.Core.Contracts;

/// <summary>Microphone speech recognition.</summary>
public interface ISpeechToText : IAsyncDisposable
{
    bool IsSupported { get; }
    bool IsListening { get; }

    event EventHandler<string>? TextRecognized;
    event EventHandler? ListeningStarted;
    event EventHandler? ListeningStopped;
    event EventHandler<string>? ErrorOccurred;

    Task StartAsync(CancellationToken ct = default);
    Task StopAsync(CancellationToken ct = default);
}
