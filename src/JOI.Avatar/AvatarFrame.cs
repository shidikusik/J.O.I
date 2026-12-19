namespace JOI.Avatar;

/// <summary>
/// One rendered instant of the avatar. All values are normalized so the
/// WPF layer only maps them to geometry/opacity — no logic in the view.
/// </summary>
public readonly record struct AvatarFrame(
    AvatarState State,
    double MouthOpen,      // 0 closed .. 1 fully open
    double EyeOpenness,    // 0 closed .. 1 open
    double HeadTilt,       // degrees, negative = left
    double EyeGazeX,       // -1 .. 1 horizontal glance
    double Pulse,          // 0..1 secondary emphasis (thinking dots, ring glow)
    double VoiceLevel);    // 0..1 raw input level (microphone / TTS amplitude)
