using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Pet.App.Animation;

/// <summary>
/// Placeholder character drawn with WPF shapes on a 128 x 128 canvas: a rounded blob with ears, eyes, a mouth
/// and one arm. Each state has a static pose (colour, eyes, mouth, arm, overlay) plus a little motion.
/// This is the one place that decides how each state looks; it is replaced by a sprite-sheet source in M6.
/// </summary>
public sealed class VectorPlaceholderSprite : ISpriteSource
{
    private static readonly Geometry Smile = Freeze("M 57,79 Q 64,86 71,79");
    private static readonly Geometry Flat = Freeze("M 58,81 L 70,81");
    private static readonly Geometry Wavy = Freeze("M 56,81 Q 60,77 64,81 Q 68,85 72,81");
    private static readonly Geometry Open = Freeze("M 58,78 Q 64,90 70,78 Z");
    private static readonly Geometry SmallO = Freeze("M 61,80 A 3,3 0 1 1 67,80 A 3,3 0 1 1 61,80");

    private static readonly IReadOnlyDictionary<AnimationState, Pose> Poses = new Dictionary<AnimationState, Pose>
    {
        [AnimationState.Idle] = new(Color.FromRgb(0x8E, 0x7C, 0xFF), 1.0, new Vector(0, 1), 0, null, Smile, "", EarsUp: false),
        [AnimationState.Listening] = new(Color.FromRgb(0xA0, 0x90, 0xFF), 1.15, new Vector(0, 0), 0, null, SmallO, "", EarsUp: true),
        [AnimationState.Thinking] = new(Color.FromRgb(0x84, 0x74, 0xF0), 0.9, new Vector(2, -3), -4, null, Flat, "• • •", EarsUp: false),
        [AnimationState.Moving] = new(Color.FromRgb(0x8E, 0x7C, 0xFF), 1.0, new Vector(3, 0), 0, null, Smile, "", EarsUp: true),
        [AnimationState.Pointing] = new(Color.FromRgb(0x8E, 0x7C, 0xFF), 1.0, new Vector(3, 0), 0, -18, Smile, "", EarsUp: true),
        [AnimationState.Celebrate] = new(Color.FromRgb(0xFF, 0xC2, 0x4B), 0.6, new Vector(0, 0), 0, -70, Open, "✦", EarsUp: true),
        [AnimationState.Confused] = new(Color.FromRgb(0xA9, 0x9B, 0xD6), 1.0, new Vector(-2, -1), 12, null, Wavy, "?", EarsUp: false),
        [AnimationState.Paused] = new(Color.FromRgb(0xA3, 0xA1, 0xB5), 0.12, new Vector(0, 0), 0, null, Flat, "Zzz", EarsUp: false),
    };

    private readonly Canvas _root = new() { Width = 128, Height = 128, Background = Brushes.Transparent };
    private readonly SolidColorBrush _bodyFill = new();
    private readonly SolidColorBrush _bodyStroke = new();
    private readonly ScaleTransform _squash = new();
    private readonly RotateTransform _tilt = new();
    private readonly TranslateTransform _bob = new();
    private readonly TranslateTransform _ears = new();
    private readonly ScaleTransform _eyelids = new() { CenterX = 24, CenterY = 10 };
    private readonly TranslateTransform _pupils = new();
    private readonly RotateTransform _arm = new() { CenterX = 0, CenterY = 4.5 };
    private readonly TranslateTransform _overlayDrift = new();
    private readonly Path _mouth = new() { Stroke = new SolidColorBrush(Color.FromRgb(0x2B, 0x22, 0x55)), StrokeThickness = 2.2, StrokeEndLineCap = PenLineCap.Round, StrokeStartLineCap = PenLineCap.Round };
    private readonly Border _armShape;
    private readonly TextBlock _overlay = new() { FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromRgb(0x2B, 0x22, 0x55)) };
    private readonly TextBlock _label = new() { FontSize = 11, Foreground = new SolidColorBrush(Color.FromRgb(0x2B, 0x22, 0x55)), Text = "thinking…" };
    private readonly Stopwatch _blinkClock = Stopwatch.StartNew();
    private readonly Random _random = new();
    private TimeSpan _nextBlink;
    private AnimationState? _posed;

    /// <summary>Builds the shape tree.</summary>
    public VectorPlaceholderSprite()
    {
        _nextBlink = NextBlinkDelay();

        // Ground shadow stays put while the figure bobs.
        Add(_root, new Ellipse { Width = 70, Height = 10, Fill = new SolidColorBrush(Color.FromArgb(0x40, 0, 0, 0)) }, 29, 113);

        var figure = new Canvas { Width = 128, Height = 128, RenderTransformOrigin = new Point(0.5, 0.88) };
        figure.RenderTransform = new TransformGroup { Children = { _squash, _tilt, _bob } };
        _root.Children.Add(figure);

        // Ears sit behind the body and lift when attentive.
        var ears = new Canvas { RenderTransform = _ears };
        Add(ears, Ear(-14), 32, 22);
        Add(ears, Ear(14), 74, 22);
        figure.Children.Add(ears);

        _armShape = new Border { Width = 30, Height = 9, CornerRadius = new CornerRadius(4.5), Background = _bodyFill, BorderBrush = _bodyStroke, BorderThickness = new Thickness(1.5), RenderTransform = _arm };
        Add(figure, _armShape, 100, 76);

        Add(figure, new Border { Width = 88, Height = 78, CornerRadius = new CornerRadius(44, 44, 34, 34), Background = _bodyFill, BorderBrush = _bodyStroke, BorderThickness = new Thickness(2) }, 20, 34);
        Add(figure, new Ellipse { Width = 50, Height = 26, Fill = new SolidColorBrush(Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF)) }, 39, 82);
        Add(figure, new Ellipse { Width = 10, Height = 6, Fill = new SolidColorBrush(Color.FromArgb(0x90, 0xFF, 0x8F, 0xB1)) }, 34, 74);
        Add(figure, new Ellipse { Width = 10, Height = 6, Fill = new SolidColorBrush(Color.FromArgb(0x90, 0xFF, 0x8F, 0xB1)) }, 84, 74);

        var eyes = new Canvas { Width = 48, Height = 20, RenderTransform = _eyelids };
        var pupils = new Canvas { RenderTransform = _pupils };
        foreach (var x in new[] { 4.0, 28.0 })
        {
            Add(eyes, new Ellipse { Width = 16, Height = 19, Fill = Brushes.White, Stroke = new SolidColorBrush(Color.FromRgb(0x2B, 0x22, 0x55)), StrokeThickness = 1.2 }, x, 0);
            Add(pupils, new Ellipse { Width = 8, Height = 10, Fill = new SolidColorBrush(Color.FromRgb(0x2B, 0x22, 0x55)) }, x + 4, 5);
        }

        eyes.Children.Add(pupils);
        Add(figure, eyes, 40, 52);
        figure.Children.Add(_mouth);

        var overlayHost = new Canvas { RenderTransform = _overlayDrift };
        Add(overlayHost, _overlay, 96, 4);
        _root.Children.Add(overlayHost);
        Add(_root, _label, 30, 0);
    }

    /// <inheritdoc />
    public UIElement View => _root;

    /// <inheritdoc />
    public void Render(AnimationState state, TimeSpan elapsed)
    {
        var pose = Poses[state];
        if (_posed != state)
        {
            ApplyPose(state, pose);
        }

        var t = elapsed.TotalSeconds;
        var breathe = 1 + (0.02 * Math.Sin(t * 2.4));
        _squash.ScaleX = 1;
        _squash.ScaleY = breathe;
        _bob.Y = 0;
        _tilt.Angle = pose.Tilt;
        _overlayDrift.Y = 0;
        _eyelids.ScaleY = pose.EyeOpen;
        _label.Visibility = Visibility.Collapsed;

        switch (state)
        {
            case AnimationState.Idle:
            case AnimationState.Listening:
                _eyelids.ScaleY = IsBlinking() ? 0.1 : pose.EyeOpen;
                break;
            case AnimationState.Thinking:
                _overlay.Opacity = 0.4 + (0.6 * Math.Abs(Math.Sin(t * 3)));
                // Plan 3.3: a visible "thinking…" label once the wait passes 1.5 s.
                _label.Visibility = elapsed >= TimeSpan.FromSeconds(1.5) ? Visibility.Visible : Visibility.Collapsed;
                break;
            case AnimationState.Moving:
                _bob.Y = -Math.Abs(Math.Sin(t * 10)) * 5;
                _tilt.Angle = 4 * Math.Sin(t * 10);
                break;
            case AnimationState.Pointing:
                _arm.Angle = (pose.ArmAngle ?? 0) + (4 * Math.Sin(t * 4));
                break;
            case AnimationState.Celebrate:
                var hop = Math.Abs(Math.Sin(t * 8));
                _bob.Y = -hop * 10;
                _squash.ScaleX = 1 + (0.04 * (1 - hop));
                _squash.ScaleY = 1 - (0.04 * (1 - hop));
                _overlay.Opacity = 0.5 + (0.5 * Math.Sin(t * 12));
                break;
            case AnimationState.Confused:
                _tilt.Angle = pose.Tilt + (3 * Math.Sin(t * 2));
                _overlayDrift.Y = -2 * Math.Abs(Math.Sin(t * 3));
                break;
            case AnimationState.Paused:
                _squash.ScaleY = 0.97 + (0.03 * Math.Sin(t * 1.2));
                _overlayDrift.Y = -((t * 6) % 10);
                _overlay.Opacity = 1 - (((t * 6) % 10) / 14);
                break;
        }
    }

    private void ApplyPose(AnimationState state, Pose pose)
    {
        _posed = state;
        _bodyFill.Color = pose.Body;
        _bodyStroke.Color = Darken(pose.Body, 0.7);
        _pupils.X = pose.Pupil.X;
        _pupils.Y = pose.Pupil.Y;
        _ears.Y = pose.EarsUp ? -6 : 0;
        _mouth.Data = pose.Mouth;
        _mouth.Fill = pose.Mouth == Open ? _mouth.Stroke : null;
        _armShape.Visibility = pose.ArmAngle is null ? Visibility.Collapsed : Visibility.Visible;
        _arm.Angle = pose.ArmAngle ?? 0;
        _overlay.Text = pose.Overlay;
        _overlay.FontSize = state == AnimationState.Confused ? 30 : 16;
        _overlay.Opacity = 1;
    }

    private bool IsBlinking()
    {
        var now = _blinkClock.Elapsed;
        if (now < _nextBlink)
        {
            return false;
        }

        if (now < _nextBlink + TimeSpan.FromMilliseconds(140))
        {
            return true;
        }

        _blinkClock.Restart();
        _nextBlink = NextBlinkDelay();
        return false;
    }

    private TimeSpan NextBlinkDelay() => TimeSpan.FromSeconds(3 + (_random.NextDouble() * 4));

    private Ellipse Ear(double angle) => new()
    {
        Width = 22,
        Height = 30,
        Fill = _bodyFill,
        Stroke = _bodyStroke,
        StrokeThickness = 2,
        RenderTransformOrigin = new Point(0.5, 1),
        RenderTransform = new RotateTransform(angle),
    };

    private static void Add(Canvas canvas, UIElement child, double left, double top)
    {
        Canvas.SetLeft(child, left);
        Canvas.SetTop(child, top);
        canvas.Children.Add(child);
    }

    private static Color Darken(Color c, double f) =>
        Color.FromRgb((byte)(c.R * f), (byte)(c.G * f), (byte)(c.B * f));

    private static Geometry Freeze(string data)
    {
        var geometry = Geometry.Parse(data);
        geometry.Freeze();
        return geometry;
    }

    private sealed record Pose(Color Body, double EyeOpen, Vector Pupil, double Tilt, double? ArmAngle, Geometry Mouth, string Overlay, bool EarsUp);
}
