using System.Speech.Synthesis;
using JOI.Core.Contracts;
using VoiceInfo = JOI.Core.Contracts.VoiceInfo;

namespace JOI.Voice;

/// <summary>Text-to-speech via Windows' built-in voices (System.Speech).</summary>
public sealed class WindowsTextToSpeech : ITextToSpeech
{
    private readonly object _gate = new();
    private SpeechSynthesizer? _synth;
    private bool _disposed;

    public bool IsSupported
    {
        get
        {
            try
            {
                using var probe = new SpeechSynthesizer();
                return probe.GetInstalledVoices().Count > 0;
            }
            catch
            {
                return false;
            }
        }
    }

    public bool IsSpeaking { get; private set; }

    public event EventHandler? SpeakingStarted;
    public event EventHandler? SpeakingFinished;
    public event EventHandler<string>? ErrorOccurred;

    public IReadOnlyList<VoiceInfo> GetVoices()
    {
        try
        {
            using var probe = new SpeechSynthesizer();
            return probe.GetInstalledVoices()
                .Where(v => v.Enabled)
                .Select(v =>
                {
                    var info = v.VoiceInfo;
                    return new JOI.Core.Contracts.VoiceInfo(
                        info.Name,
                        info.Culture?.Name ?? "",
                        info.Gender.ToString());
                })
                .ToList();
        }
        catch
        {
            return Array.Empty<VoiceInfo>();
        }
    }

    public Task SpeakAsync(string text, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(text)) return Task.CompletedTask;
        ct.ThrowIfCancellationRequested();

        SpeechSynthesizer synth;
        lock (_gate)
        {
            if (_disposed) return Task.CompletedTask;
            _synth ??= CreateSynth();
            synth = _synth;
        }

        var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        void Completed(object? s, SpeakCompletedEventArgs e)
        {
            synth.SpeakCompleted -= Completed;
            IsSpeaking = false;
            if (e.Error is not null)
            {
                ErrorOccurred?.Invoke(this, e.Error.Message);
                tcs.TrySetException(e.Error);
            }
            else
            {
                SpeakingFinished?.Invoke(this, EventArgs.Empty);
                tcs.TrySetResult();
            }
        }

        lock (_gate)
        {
            if (_disposed) { tcs.SetResult(); return tcs.Task; }
            synth.SpeakCompleted += Completed;
            IsSpeaking = true;
            SpeakingStarted?.Invoke(this, EventArgs.Empty);
            try
            {
                synth.SpeakAsync(text);
            }
            catch (Exception ex)
            {
                synth.SpeakCompleted -= Completed;
                IsSpeaking = false;
                ErrorOccurred?.Invoke(this, ex.Message);
                tcs.TrySetException(ex);
            }
        }

        if (ct.CanBeCanceled)
        {
            ct.Register(() =>
            {
                try { synth.SpeakAsyncCancelAll(); } catch { /* already done */ }
                tcs.TrySetCanceled(ct);
            });
        }

        return tcs.Task;
    }

    public Task StopAsync()
    {
        lock (_gate)
        {
            try { _synth?.SpeakAsyncCancelAll(); } catch { /* not speaking */ }
            IsSpeaking = false;
        }
        return Task.CompletedTask;
    }

    private SpeechSynthesizer CreateSynth()
    {
        var synth = new SpeechSynthesizer();
        synth.SetOutputToDefaultAudioDevice();
        synth.Rate = 1;       // slightly brisk, still calm
        synth.Volume = 100;
        return synth;
    }

    public ValueTask DisposeAsync()
    {
        lock (_gate)
        {
            if (_disposed) return ValueTask.CompletedTask;
            _disposed = true;
            try { _synth?.SpeakAsyncCancelAll(); } catch { }
            _synth?.Dispose();
            _synth = null;
        }
        return ValueTask.CompletedTask;
    }
}
