using JOI.Avatar;
using JOI.TestKit;

namespace JOI.UnitTests;

public sealed class AvatarAnimatorTests
{
    private static AvatarFrame[] Run(AvatarAnimator a, int frames, double dt = 1.0 / 30.0)
    {
        var result = new AvatarFrame[frames];
        for (var i = 0; i < frames; i++) result[i] = a.Advance(dt);
        return result;
    }

    [Test]
    public void Starts_idle()
    {
        var a = new AvatarAnimator();
        Assert.Equal(AvatarState.Idle, a.State);
        Assert.Equal(AvatarState.Idle, a.Advance(0.033).State);
    }

    [Test]
    public void State_changes_are_reflected_immediately()
    {
        var a = new AvatarAnimator();
        a.SetState(AvatarState.Thinking);
        Assert.Equal(AvatarState.Thinking, a.Advance(0.01).State);
        a.SetState(AvatarState.Speaking);
        Assert.Equal(AvatarState.Speaking, a.Advance(0.01).State);
    }

    [Test]
    public void All_frames_stay_within_normalized_bounds()
    {
        var a = new AvatarAnimator();
        foreach (var state in Enum.GetValues<AvatarState>())
        {
            a.SetState(state);
            a.SetVoiceLevel(1.0);
            foreach (var f in Run(a, 60))
            {
                Assert.InRange(f.MouthOpen, 0, 1, $"{state} mouth");
                Assert.InRange(f.EyeOpenness, 0, 1, $"{state} eyes");
                Assert.InRange(f.HeadTilt, -12, 12, $"{state} tilt");
                Assert.InRange(f.EyeGazeX, -1, 1, $"{state} gaze");
                Assert.InRange(f.Pulse, 0, 1, $"{state} pulse");
                Assert.InRange(f.VoiceLevel, 0, 1, $"{state} voice");
            }
        }
    }

    [Test]
    public void Speaking_opens_mouth_with_voice()
    {
        var a = new AvatarAnimator();
        a.SetState(AvatarState.Speaking);
        a.SetVoiceLevel(1.0);
        // Let the smoothing attack catch up.
        var last = default(AvatarFrame);
        for (var i = 0; i < 30; i++) last = a.Advance(1.0 / 30.0);
        Assert.True(last.MouthOpen > 0.5, $"mouth {last.MouthOpen} should open with loud input");
    }

    [Test]
    public void Idle_keeps_mouth_nearly_closed()
    {
        var a = new AvatarAnimator();
        a.SetVoiceLevel(1.0); // ignored outside listening/speaking
        var max = 0.0;
        foreach (var f in Run(a, 90)) max = Math.Max(max, f.MouthOpen);
        Assert.True(max < 0.15, $"idle mouth max {max}");
    }

    [Test]
    public void Blinks_eventually_close_the_eyes()
    {
        var a = new AvatarAnimator();
        var minEyes = 1.0;
        foreach (var f in Run(a, 300)) minEyes = Math.Min(minEyes, f.EyeOpenness);
        Assert.True(minEyes < 0.2, $"blink reached {minEyes}");
    }

    [Test]
    public void Huge_dt_is_clamped()
    {
        var a = new AvatarAnimator();
        var f = a.Advance(10); // hitch — must not explode
        Assert.InRange(f.MouthOpen, 0, 1);
        Assert.InRange(f.HeadTilt, -12, 12);
    }

    [Test]
    public void Disconnected_dims_the_eyes_over_time()
    {
        var a = new AvatarAnimator();
        a.SetState(AvatarState.Disconnected);
        var first = a.Advance(0.033);
        for (var i = 0; i < 60; i++) a.Advance(0.033);
        var later = a.Advance(0.033);
        Assert.True(later.EyeOpenness < first.EyeOpenness, "eyes dim");
        Assert.True(later.Pulse < 0.2, "glow fades");
    }
}
