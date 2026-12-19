using System.Globalization;
using System.Speech.Recognition;
using JOI.Core.Contracts;

namespace JOI.Voice;

/// <summary>
/// Microphone dictation via Windows Speech Recognition (System.Speech).
/// Uses the installed recognizer for the requested culture (falls back to the
/// default installed culture). Raises events on a background thread — the UI
/// layer must marshal to the dispatcher.
/// </summary>
public sealed class WindowsSpeechToText : ISpeechToText
{
    private readonly string _culture;
    private SpeechRecognitionEngine? _engine;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private bool _disposed;

    public WindowsSpeechToText(string? culture = null)
    {
        _culture = culture ?? CultureInfo.CurrentUICulture.Name;
    }

    public bool IsSupported
    {
        get
        {
            try
            {
                var info = FindCulture(_culture);
                return info is not null;
            }
            catch
            {
                return false;
            }
        }
    }

    public bool IsListening { get; private set; }

    public event EventHandler<string>? TextRecognized;
    public event EventHandler? ListeningStarted;
    public event EventHandler? ListeningStopped;
    public event EventHandler<string>? ErrorOccurred;

    public async Task StartAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (IsListening || _disposed) return;

            var info = FindCulture(_culture) ?? throw new InvalidOperationException(
                "No speech recognizer is installed for this language. Install a Windows speech recognition pack in Windows Settings.");

            _engine = new SpeechRecognitionEngine(info.Culture);
            _engine.LoadGrammar(new DictationGrammar());
            _engine.SpeechRecognized += OnRecognized;
            _engine.SpeechRecognitionRejected += OnRejected;
            _engine.RecognizeCompleted += OnCompleted;
            _engine.SetInputToDefaultAudioDevice();
            _engine.RecognizeAsync(RecognizeMode.Multiple);

            IsListening = true;
            ListeningStarted?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            ErrorOccurred?.Invoke(this, ex.Message);
            throw;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task StopAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (!IsListening) return;
            IsListening = false;

            var engine = _engine;
            _engine = null;
            if (engine is not null)
            {
                engine.SpeechRecognized -= OnRecognized;
                engine.SpeechRecognitionRejected -= OnRejected;
                engine.RecognizeCompleted -= OnCompleted;
                try { engine.RecognizeAsyncStop(); } catch { /* already stopped */ }
                engine.Dispose();
            }
            ListeningStopped?.Invoke(this, EventArgs.Empty);
        }
        finally
        {
            _gate.Release();
        }
    }

    private void OnRecognized(object? sender, SpeechRecognizedEventArgs e)
    {
        var text = e.Result?.Text;
        if (string.IsNullOrWhiteSpace(text)) return;
        if (e.Result is null || e.Result.Confidence < 0.4f) return;
        TextRecognized?.Invoke(this, text.Trim());
    }

    private void OnRejected(object? sender, SpeechRecognitionRejectedEventArgs e)
    {
        // Silence / noise — not an error, nothing to surface.
    }

    private void OnCompleted(object? sender, RecognizeCompletedEventArgs e)
    {
        if (e.Error is not null)
        {
            IsListening = false;
            ErrorOccurred?.Invoke(this, e.Error.Message);
            ListeningStopped?.Invoke(this, EventArgs.Empty);
        }
    }

    private static RecognizerInfo? FindCulture(string cultureName)
    {
        var installed = SpeechRecognitionEngine.InstalledRecognizers();
        if (installed.Count == 0) return null;

        foreach (var info in installed)
        {
            if (string.Equals(info.Culture.Name, cultureName, StringComparison.OrdinalIgnoreCase))
                return info;
        }
        // Language prefix match (ru-RU → ru).
        var prefix = cultureName.Split('-')[0];
        foreach (var info in installed)
        {
            if (info.Culture.Name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return info;
        }
        return installed[0];
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        try { await StopAsync().ConfigureAwait(false); } catch { /* teardown */ }
        _gate.Dispose();
    }
}
