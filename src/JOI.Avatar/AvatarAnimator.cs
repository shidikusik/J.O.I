namespace JOI.Avatar;

/// <summary>
/// Deterministic, frame-rate-independent animation brain.
/// Pure math — unit-testable without any UI framework.
/// Call <see cref="Advance"/> from a DispatcherTimer (~30 FPS) and hand the
/// resulting frame to the view.
/// </summary>
public sealed class AvatarAnimator
{
    public const double FramesPerSecond = 30.0;

    private AvatarState _state = AvatarState.Idle;
    private double _time;                 // seconds since start
    private double _voiceLevel;           // external input (mic/TTS)
    private double _smoothedVoice;
    private double _blinkTimer = 2.0;
    private double _blinkPhase = -1.0;    // <0 = not blinking
    private double _stateTime;            // seconds in current state
    private readonly Random _rng = new(12345);

    public AvatarState State => _state;

    /// <summary>Moves the avatar into a new state (no-op if unchanged).</summary>
    public void SetState(AvatarState state)
    {
        if (state == _state) return;
        _state = state;
        _stateTime = 0;
        if (state == AvatarState.Listening || state == AvatarState.Speaking)
        {
            _blinkTimer = Math.Max(_blinkTimer, 1.2);
        }
    }

    /// <summary>External loudness input, 0..1 (microphone level or TTS amplitude).</summary>
    public void SetVoiceLevel(double level) =>
        _voiceLevel = Math.Clamp(level, 0, 1);

    /// <summary>Advances time by <paramref name="dt"/> seconds and returns the new frame.</summary>
    public AvatarFrame Advance(double dt)
    {
        if (dt < 0) dt = 0;
        if (dt > 0.25) dt = 0.25; // clamp big hitches
        _time += dt;
        _stateTime += dt;

        // Smooth voice input (attack fast, release slow).
        var target = _state is AvatarState.Listening or AvatarState.Speaking ? _voiceLevel : 0;
        var rate = target > _smoothedVoice ? 18.0 : 6.0;
        _smoothedVoice += (target - _smoothedVoice) * Math.Min(1.0, rate * dt);

        UpdateBlink(dt);

        return _state switch
        {
            AvatarState.Idle => IdleFrame(),
            AvatarState.Listening => ListeningFrame(),
            AvatarState.Thinking => ThinkingFrame(),
            AvatarState.Speaking => SpeakingFrame(),
            AvatarState.Processing => ProcessingFrame(),
            AvatarState.Disconnected => DisconnectedFrame(),
            _ => IdleFrame()
        };
    }

    private void UpdateBlink(double dt)
    {
        if (_blinkPhase >= 0)
        {
            _blinkPhase += dt * 14; // ~70 ms blink
            if (_blinkPhase > 1) { _blinkPhase = -1.0; _blinkTimer = 2.0 + _rng.NextDouble() * 3.0; }
        }
        else
        {
            _blinkTimer -= dt;
            if (_blinkTimer <= 0) _blinkPhase = 0;
        }
    }

    private double BlinkClose()
    {
        if (_blinkPhase < 0) return 0;
        // 0 → 1 → 0 over the blink phase.
        return Math.Sin(_blinkPhase * Math.PI);
    }

    private AvatarFrame IdleFrame()
    {
        var breath = 0.5 + 0.5 * Math.Sin(_time * 1.4);          // slow breathing
        var tilt = Math.Sin(_time * 0.6) * 1.6;                  // gentle sway
        var gaze = Math.Sin(_time * 0.35) * 0.25;
        return new AvatarFrame(
            _state,
            MouthOpen: 0.02 + breath * 0.02,
            EyeOpenness: 1.0 - BlinkClose(),
            HeadTilt: tilt,
            EyeGazeX: gaze,
            Pulse: breath * 0.35,
            VoiceLevel: _smoothedVoice);
    }

    private AvatarFrame ListeningFrame()
    {
        var tilt = Math.Sin(_time * 0.9) * 1.0 - 1.2;            // slight attentive lean
        var gaze = Math.Clamp(Math.Sin(_time * 1.1) * 0.4, -0.5, 0.5);
        return new AvatarFrame(
            _state,
            MouthOpen: Math.Min(0.35, _smoothedVoice * 0.6),      // subtle reaction to user voice
            EyeOpenness: 1.0 - BlinkClose() * 0.8,
            HeadTilt: tilt,
            EyeGazeX: gaze,
            Pulse: 0.4 + 0.3 * Math.Sin(_time * 3.0),
            VoiceLevel: _smoothedVoice);
    }

    private AvatarFrame ThinkingFrame()
    {
        // Eyes drift upward-side to side — "searching for an answer".
        var gaze = Math.Sin(_stateTime * 2.4) * 0.7;
        var tilt = -2.0 + Math.Sin(_stateTime * 1.6) * 1.5;
        return new AvatarFrame(
            _state,
            MouthOpen: 0.03,
            EyeOpenness: 0.85 - BlinkClose() * 0.7,
            HeadTilt: tilt,
            EyeGazeX: gaze,
            Pulse: 0.5 + 0.5 * Math.Sin(_stateTime * 4.0),
            VoiceLevel: _smoothedVoice);
    }

    private AvatarFrame SpeakingFrame()
    {
        // Mouth follows smoothed voice level with a small floor so the
        // avatar never freezes mid-sentence.
        var mouth = Math.Clamp(0.12 + _smoothedVoice * 0.85, 0.05, 1.0);
        var tilt = Math.Sin(_stateTime * 2.0) * 1.2;
        return new AvatarFrame(
            _state,
            MouthOpen: mouth,
            EyeOpenness: 1.0 - BlinkClose(),
            HeadTilt: tilt,
            EyeGazeX: Math.Sin(_stateTime * 0.8) * 0.3,
            Pulse: 0.55 + mouth * 0.45,
            VoiceLevel: _smoothedVoice);
    }

    private AvatarFrame ProcessingFrame()
    {
        // Deterministic loading pulse for local work (memory extraction etc.).
        var pulse = 0.5 + 0.5 * Math.Sin(_stateTime * 6.0);
        return new AvatarFrame(
            _state,
            MouthOpen: 0.02,
            EyeOpenness: 0.9 - BlinkClose() * 0.6,
            HeadTilt: Math.Sin(_stateTime * 3.0) * 0.8,
            EyeGazeX: 0,
            Pulse: pulse,
            VoiceLevel: 0);
    }

    private AvatarFrame DisconnectedFrame()
    {
        // Eyes dim to half, slow droop.
        var droop = Math.Min(1.0, _stateTime * 0.5);
        return new AvatarFrame(
            _state,
            MouthOpen: 0,
            EyeOpenness: (1.0 - BlinkClose()) * (1.0 - 0.55 * droop),
            HeadTilt: 3.0 * droop,
            EyeGazeX: 0,
            Pulse: Math.Max(0.05, 0.3 - _stateTime * 0.1),
            VoiceLevel: 0);
    }
}
