using System.Globalization;
using System.Windows;
using System.Windows.Media;
using JOI.Avatar;
using Pen = System.Windows.Media.Pen;

namespace JOI.App.Views;

/// <summary>
/// Code-drawn monochrome avatar: ring, eyes, mouth and state pulse — all
/// derived from an <see cref="AvatarFrame"/>. No images, no gradients.
/// </summary>
public sealed class AvatarView : FrameworkElement
{
    public static readonly DependencyProperty FrameProperty = DependencyProperty.Register(
        nameof(Frame), typeof(AvatarFrame), typeof(AvatarView),
        new FrameworkPropertyMetadata(default(AvatarFrame), FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly Pen RingPen = new(new SolidColorBrush(Color.FromRgb(0xF2, 0xF2, 0xF2)), 3);
    private static readonly SolidColorBrush EyeBrush = new(Color.FromRgb(0xF2, 0xF2, 0xF2));
    private static readonly SolidColorBrush MouthBrush = new(Color.FromRgb(0xF2, 0xF2, 0xF2));
    private static readonly SolidColorBrush DimBrush = new(Color.FromRgb(0x88, 0x88, 0x88));

    static AvatarView()
    {
        RingPen.Freeze();
        EyeBrush.Freeze();
        MouthBrush.Freeze();
        DimBrush.Freeze();
    }

    public AvatarFrame Frame
    {
        get => (AvatarFrame)GetValue(FrameProperty);
        set => SetValue(FrameProperty, value);
    }

    protected override void OnRender(DrawingContext dc)
    {
        var frame = Frame;
        var w = ActualWidth;
        var h = ActualHeight;
        if (w <= 4 || h <= 4) return;

        var cx = w / 2;
        var cy = h / 2;
        var r = Math.Min(w, h) * 0.40;

        var tiltRadians = frame.HeadTilt * Math.PI / 180.0;
        var cos = Math.Cos(tiltRadians);
        var sin = Math.Sin(tiltRadians);

        Point Local(double lx, double ly) => new(cx + lx * cos - ly * sin, cy + lx * sin + ly * cos);

        // Outer state ring — brightness follows Pulse; muted when disconnected.
        var ringOpacity = frame.State == AvatarState.Disconnected
            ? 0.25 + frame.Pulse * 0.35
            : 0.55 + frame.Pulse * 0.45;
        dc.DrawEllipse(null, new Pen(new SolidColorBrush(Color.FromArgb((byte)(ringOpacity * 255), 0xFF, 0xFF, 0xFF)), 2.5),
            new Point(cx, cy), r + 7, r + 7);

        // Face ring.
        dc.DrawEllipse(null, RingPen, new Point(cx, cy), r, r);

        // Eyes: openness → vertical radius; gaze shifts horizontally.
        var eyeY = -r * 0.18;
        var eyeDX = r * 0.34;
        var eyeOpen = Math.Clamp(frame.EyeOpenness, 0, 1);
        var eyeR = r * 0.16;
        var eyeRy = Math.Max(0.6, eyeR * eyeOpen);
        var gaze = frame.EyeGazeX * eyeR * 0.45;
        var eyeBrush = frame.State == AvatarState.Disconnected ? DimBrush : EyeBrush;

        dc.DrawEllipse(eyeBrush, null, Local(-eyeDX + gaze, eyeY), eyeR, eyeRy);
        dc.DrawEllipse(eyeBrush, null, Local(eyeDX + gaze, eyeY), eyeR, eyeRy);

        // Mouth: openness → height of a rounded bar / arc.
        var mouthY = r * 0.34;
        var mouthW = r * 0.62;
        var open = Math.Clamp(frame.MouthOpen, 0, 1);
        if (open < 0.06)
        {
            // Closed smile — short arc.
            var geometry = new PathGeometry();
            var figure = new PathFigure { StartPoint = Local(-mouthW / 2, mouthY), IsClosed = false };
            figure.Segments.Add(new QuadraticBezierSegment(
                Local(0, mouthY + r * 0.18),
                Local(mouthW / 2, mouthY),
                true));
            geometry.Figures.Add(figure);
            geometry.Freeze();
            dc.DrawGeometry(null, MouthPen(), geometry);
        }
        else
        {
            // Open mouth — ellipse growing with openness.
            var mouthRy = 2 + open * r * 0.30;
            dc.DrawEllipse(MouthBrush, null, Local(0, mouthY), mouthW / 2, mouthRy);
        }

        // Thinking/processing accent: small orbiting dot.
        if (frame.State is AvatarState.Thinking or AvatarState.Processing)
        {
            var t = Environment.TickCount / 1000.0;
            var speed = frame.State == AvatarState.Thinking ? 2.2 : 5.0;
            var a = t * speed;
            var dot = Local(Math.Cos(a) * (r + 7), Math.Sin(a) * (r + 7));
            dc.DrawEllipse(EyeBrush, null, dot, 3, 3);
        }

        // Listening ring pulse — subtle expanding hint.
        if (frame.State == AvatarState.Listening)
        {
            var pulseR = r + 7 + frame.VoiceLevel * 14;
            dc.DrawEllipse(null, new Pen(new SolidColorBrush(Color.FromArgb((byte)((0.15 + frame.VoiceLevel * 0.5) * 255), 0xFF, 0xFF, 0xFF)), 1.2),
                new Point(cx, cy), pulseR, pulseR);
        }
    }

    private static Pen MouthPen() => _mouthPen ??= MakeMouthPen();
    private static Pen? _mouthPen;

    private static Pen MakeMouthPen()
    {
        var p = new Pen(MouthBrush, 2.5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        p.Freeze();
        return p;
    }
}
