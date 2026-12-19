using System.Windows.Threading;
using JOI.Avatar;

namespace JOI.App.ViewModels;

/// <summary>
/// Drives the avatar: owns the animator + a 30 FPS dispatcher timer and
/// publishes the current frame for the view. Thread-safe entry points for
/// state changes coming from chat/voice code.
/// </summary>
public sealed class AvatarViewModel : ObservableObject, IDisposable
{
    private readonly AvatarAnimator _animator = new();
    private readonly DispatcherTimer _timer;
    private AvatarFrame _frame;

    public AvatarViewModel()
    {
        _frame = _animator.Advance(0);
        _timer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(1000.0 / AvatarAnimator.FramesPerSecond)
        };
        _timer.Tick += (_, _) =>
        {
            _frame = _animator.Advance(_timer.Interval.TotalSeconds);
            OnPropertyChanged(nameof(Frame));
            OnPropertyChanged(nameof(State));
        };
        _timer.Start();
    }

    public AvatarFrame Frame => _frame;

    public AvatarState State => _animator.State;

    /// <summary>Switch the avatar state (safe from any thread; marshals to UI).</summary>
    public void SetState(AvatarState state)
    {
        if (System.Windows.Application.Current?.Dispatcher is { } dispatcher && !dispatcher.CheckAccess())
        {
            dispatcher.BeginInvoke(() => SetState(state));
            return;
        }
        if (_animator.State == state) return;
        _animator.SetState(state);
        OnPropertyChanged(nameof(State));
    }

    /// <summary>Loudness input 0..1 (microphone while listening).</summary>
    public void SetVoiceLevel(double level)
    {
        if (System.Windows.Application.Current?.Dispatcher is { } dispatcher && !dispatcher.CheckAccess())
        {
            dispatcher.BeginInvoke(() => SetVoiceLevel(level));
            return;
        }
        _animator.SetVoiceLevel(level);
    }

    public void Dispose()
    {
        _timer.Stop();
    }
}
