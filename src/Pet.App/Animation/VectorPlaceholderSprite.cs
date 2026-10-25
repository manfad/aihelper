using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Pet.App.Animation;

/// <summary>
/// Placeholder character drawn with WPF shapes on a 128 x 128 canvas: a rounded blob with ears, eyes, a mouth and one
/// arm on the right. Each state has a static pose (colour, eyes, mouth, arm) plus a little motion; the effects ("?", Z,
/// think bubble, sparkles, hearts) come from the <see cref="EffectsLayer"/> at <see cref="Anchors"/>. It needs no files,
/// so it is the fallback pack and stays selectable as "Placeholder".
/// </summary>
public sealed class VectorPlaceholderSprite : ISpriteSource
{
    /// <summary>Where the effects attach on this figure (percent of the square).</summary>
    public static readonly SpriteAnchors Anchors = new(
        CheekL: new Point(30, 60),
        CheekR: new Point(70, 60),
        Sweat: new Point(20, 34),
        Mark: new Point(80, 8),
        Think: new Point(80, 10),
        Heart: new Point(50, 12),
        Hand: new Point(95, 57));

    private static readonly Geometry Smile = Freeze("M 57,79 Q 64,86 71,79");
    private static readonly Geometry Flat = Freeze("M 58,81 L 70,81");
    private static readonly Geometry Wavy = Freeze("M 56,81 Q 60,77 64,81 Q 68,85 72,81");
    private static readonly Geometry Open = Freeze("M 58,78 Q 64,90 70,78 Z");
    private static readonly Geometry SmallO = Freeze("M 61,80 A 3,3 0 1 1 67,80 A 3,3 0 1 1 61,80");
    private static readonly Geometry Pout = Freeze("M 59,82 Q 64,78 69,82");

    private static readonly IReadOnlyDictionary<AnimationState, Pose> Poses = new Dictionary<AnimationState, Pose>
    {
        [AnimationState.Idle] = new(Color.FromRgb(0x8E, 0x7C, 0xFF), 1.0, new Vector(0, 1), 0, null, Smile, EarsUp: false),
        [AnimationState.Listening] = new(Color.FromRgb(0xA0, 0x90, 0xFF), 1.15, new Vector(0, 0), 0, null, SmallO, EarsUp: true),
        [AnimationState.Thinking] = new(Color.FromRgb(0x84, 0x74, 0xF0), 0.9, new Vector(2, -3), -4, null, Flat, EarsUp: false),
        [AnimationState.Moving] = new(Color.FromRgb(0x8E, 0x7C, 0xFF), 1.0, new Vector(3, 0), 0, null, Smile, EarsUp: true),
        [AnimationState.Pointing] = new(Color.FromRgb(0x8E, 0x7C, 0xFF), 1.0, new Vector(3, 0), 0, -18, Smile, EarsUp: true),
        [AnimationState.Celebrate] = new(Color.FromRgb(0xFF, 0xC2, 0x4B), 0.6, new Vector(0, 0), 0, -70, Open, EarsUp: true),
        [AnimationState.Confused] = new(Color.FromRgb(0xA9, 0x9B, 0xD6), 1.0, new Vector(-2, -1), 12, null, Wavy, EarsUp: false),
        [AnimationState.Paused] = new(Color.FromRgb(0xA3, 0xA1, 0xB5), 0.12, new Vector(0, 0), 0, null, Flat, EarsUp: false),
        [AnimationState.Annoyed] = new(Color.FromRgb(0xE0, 0x7C, 0xB0), 0.7, new Vector(0, 1), 0, null, Pout, EarsUp: false),
        [AnimationState.Grooving] = new(Color.FromRgb(0xA0, 0x90, 0xFF), 0.8, new Vector(0, 0), 0, null, Smile, EarsUp: true),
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
    private readonly Path _mouth = new() { Stroke = new SolidColorBrush(Color.FromRgb(0x2B, 0x22, 0x55)), StrokeThickness = 2.2, StrokeEndLineCap = PenLineCap.Round, StrokeStartLineCap = PenLineCap.Round };
    private readonly Border _armShape;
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
    }

    /// <inheritdoc />
    public UIElement View => _root;

    /// <inheritdoc />
    public SpriteAnchors AnchorsFor(AnimationState state) => Anchors;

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
        _bob.X = 0;
        _bob.Y = 0;
        _tilt.Angle = pose.Tilt;
        _eyelids.ScaleY = pose.EyeOpen;

        switch (state)
        {
            case AnimationState.Idle:
            case AnimationState.Listening:
                _eyelids.ScaleY = IsBlinking() ? 0.1 : pose.EyeOpen;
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
                break;
            case AnimationState.Confused:
                _tilt.Angle = pose.Tilt + (3 * Math.Sin(t * 2));
                break;
            case AnimationState.Paused:
                _squash.ScaleY = 0.97 + (0.03 * Math.Sin(t * 1.2));
                break;
            case AnimationState.Annoyed:
                _squash.ScaleX = 1.05;
                _bob.X = t < 0.4 ? 1.5 * Math.Sin(t * 60) : 0;
                break;
            case AnimationState.Grooving:
                var beat = Math.Abs(Math.Sin(t * Math.PI * 110 / 60));
                _bob.Y = -beat * 5;
                _tilt.Angle = 5 * Math.Sin(t * Math.PI * 110 / 120);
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

    private sealed record Pose(Color Body, double EyeOpen, Vector Pupil, double Tilt, double? ArmAngle, Geometry Mouth, bool EarsUp);
}
