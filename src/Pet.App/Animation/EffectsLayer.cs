using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Pet.App.Animation;

/// <summary>
/// Small vector effects drawn over any character at its anchors (<see cref="SpriteAnchors"/>), on the same design square
/// so they scale with the sprite: a think bubble while thinking (and a "thinking…" label after 1.5 s, plan section 3.3),
/// a sweat drop and a "?" when confused, floating Z while paused, sparkles when celebrating, and hearts on demand (a
/// click). The anchors arrive already mirrored for the pet's facing; the shapes themselves are never mirrored, so text
/// reads the right way round. Packs never draw these; the layer never knows which pack is under it.
/// </summary>
public sealed class EffectsLayer
{
    private const double Side = SpriteStage.DesignSize;
    private static readonly TimeSpan HeartLife = TimeSpan.FromSeconds(1.2);
    private static readonly TimeSpan LabelAfter = TimeSpan.FromSeconds(1.5);
    private static readonly Brush Ink = Frozen(new SolidColorBrush(Color.FromRgb(0x3A, 0x2E, 0x4F)));
    private static readonly Brush Paper = Frozen(new SolidColorBrush(Colors.White));

    private readonly Canvas _root = new() { Width = Side, Height = Side, IsHitTestVisible = false, ClipToBounds = true };
    private readonly Canvas _think = new() { Width = 30, Height = 20 };
    private readonly Ellipse[] _thinkDots = new Ellipse[3];
    private readonly Ellipse[] _thinkTail = [Circle(6), Circle(4)];
    private readonly Border _label;
    private readonly Path _sweat;
    private readonly Canvas _question;
    private readonly RotateTransform _questionTilt = new(0, 7, 12);
    private readonly Canvas[] _zs;
    private readonly Path[] _sparkles = new Path[3];
    private readonly Path[] _hearts = new Path[3];
    private readonly TimeSpan?[] _heartStarted = new TimeSpan?[3];
    private readonly double[] _heartDrift = new double[3];
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly Random _random = new();

    /// <summary>Builds the shapes (all hidden until a state calls for them).</summary>
    public EffectsLayer()
    {
        // Think bubble: a cloud with three dots that pulse in turn, and two puffs leading back to the head.
        foreach (var puff in _thinkTail)
        {
            _root.Children.Add(puff);
        }

        _think.Children.Add(new Ellipse { Width = 30, Height = 20, Fill = Paper, Stroke = Ink, StrokeThickness = 1.2 });
        for (var i = 0; i < 3; i++)
        {
            _thinkDots[i] = new Ellipse { Width = 4, Height = 4, Fill = Ink };
            Place(_thinkDots[i], 7 + (i * 6.5), 8);
            _think.Children.Add(_thinkDots[i]);
        }

        _root.Children.Add(_think);

        _label = new Border
        {
            CornerRadius = new CornerRadius(6),
            Background = Frozen(new SolidColorBrush(Color.FromArgb(0xE6, 0xFF, 0xFF, 0xFF))),
            BorderBrush = Ink,
            BorderThickness = new Thickness(0.8),
            Padding = new Thickness(5, 0, 5, 1),
            Child = new TextBlock { Text = "thinking…", FontSize = 9, Foreground = Ink },
        };
        _root.Children.Add(_label);

        _sweat = new Path
        {
            Data = Freeze(Geometry.Parse("M 0,0 C 2,3.5 4.5,6 4.5,8.5 A 4.5,4.5 0 1 1 -4.5,8.5 C -4.5,6 -2,3.5 0,0 Z")),
            Fill = Frozen(new SolidColorBrush(Color.FromRgb(0x9A, 0xD3, 0xF5))),
            Stroke = Frozen(new SolidColorBrush(Color.FromRgb(0x3B, 0x7F, 0xB6))),
            StrokeThickness = 1,
        };
        _root.Children.Add(_sweat);

        _question = Glyph("?", 22);
        _question.RenderTransform = _questionTilt;
        _root.Children.Add(_question);

        _zs = [Glyph("z", 10), Glyph("z", 13), Glyph("Z", 15)];
        foreach (var z in _zs)
        {
            _root.Children.Add(z);
        }

        var star = Freeze(Geometry.Parse("M 0,-6 L 1.6,-1.6 6,0 1.6,1.6 0,6 -1.6,1.6 -6,0 -1.6,-1.6 Z"));
        for (var i = 0; i < _sparkles.Length; i++)
        {
            _sparkles[i] = new Path
            {
                Data = star,
                Fill = Frozen(new SolidColorBrush(Color.FromRgb(0xFF, 0xC5, 0x31))),
                Stroke = Frozen(new SolidColorBrush(Color.FromRgb(0xC9, 0x7F, 0x00))),
                StrokeThickness = 0.8,
                RenderTransform = new TransformGroup { Children = { new ScaleTransform(), new RotateTransform() } },
            };
            _root.Children.Add(_sparkles[i]);
        }

        var heart = Freeze(Geometry.Parse("M 0,3 C -1,-1 -7,-1 -7,4 C -7,8 -2,10 0,13 C 2,10 7,8 7,4 C 7,-1 1,-1 0,3 Z"));
        for (var i = 0; i < _hearts.Length; i++)
        {
            _hearts[i] = new Path
            {
                Data = heart,
                Fill = Frozen(new SolidColorBrush(Color.FromRgb(0xFF, 0x6F, 0x91))),
                Stroke = Paper,
                StrokeThickness = 1,
                RenderTransform = new ScaleTransform(),
            };
            _root.Children.Add(_hearts[i]);
        }

        HideAll();
    }

    /// <summary>The layer's element, laid over the character on the same square.</summary>
    public UIElement View => _root;

    /// <summary>Starts a heart rising from the heart anchor (a click); up to three at once.</summary>
    public void Heart()
    {
        var free = Array.FindIndex(_heartStarted, s => s is null || _clock.Elapsed - s.Value > HeartLife);
        var slot = free >= 0 ? free : 0;
        _heartStarted[slot] = _clock.Elapsed;
        _heartDrift[slot] = (_random.NextDouble() * 12) - 6;
    }

    /// <summary>Draws the effects of <paramref name="state"/> at <paramref name="anchors"/>, <paramref name="elapsed"/> after it was entered.</summary>
    public void Render(AnimationState state, TimeSpan elapsed, SpriteAnchors anchors)
    {
        HideAll();
        var t = elapsed.TotalSeconds;
        switch (state)
        {
            case AnimationState.Thinking:
                DrawThink(At(anchors.Think), t);
                if (elapsed >= LabelAfter)
                {
                    _label.Visibility = Visibility.Visible;
                    _label.Measure(new Size(Side, Side));
                    Place(_label, (Side - _label.DesiredSize.Width) / 2, Side - _label.DesiredSize.Height - 2);
                }

                break;
            case AnimationState.Confused:
                DrawSweat(At(anchors.Sweat), t);
                DrawQuestion(At(anchors.Mark), t);
                break;
            case AnimationState.Paused:
                DrawZs(At(anchors.Think), t);
                break;
            case AnimationState.Celebrate:
                DrawSparkles([At(anchors.Mark), At(anchors.Think), At(anchors.Heart)], t);
                break;
        }

        DrawHearts(At(anchors.Heart));
    }

    private void DrawThink(Point anchor, double t)
    {
        var left = Math.Clamp(anchor.X - 15, 0, Side - 30);
        var top = Math.Clamp(anchor.Y - 10, 0, Side - 20);
        Show(_think, left, top);
        for (var i = 0; i < 3; i++)
        {
            _thinkDots[i].Opacity = 0.25 + (0.75 * Math.Max(0, Math.Sin((t * 5) - (i * 0.9))));
        }

        // The puffs lead from the bubble towards the head.
        var centre = new Point(left + 15, top + 10);
        var head = new Point(Side * 0.5, Side * 0.4);
        var direction = head - centre;
        if (direction.Length > 1)
        {
            direction.Normalize();
        }

        for (var i = 0; i < _thinkTail.Length; i++)
        {
            var d = 14 + (i * 7);
            var puff = _thinkTail[i];
            Show(puff, centre.X + (direction.X * d) - (puff.Width / 2), centre.Y + (direction.Y * d) - (puff.Height / 2));
        }
    }

    private void DrawSweat(Point anchor, double t)
    {
        var phase = t % 1.4 / 1.4;
        _sweat.Opacity = phase < 0.7 ? 1 : 1 - ((phase - 0.7) / 0.3);
        Show(_sweat, Math.Clamp(anchor.X, 5, Side - 5), Math.Clamp(anchor.Y - 6 + (phase * 6), 0, Side - 14));
    }

    private void DrawQuestion(Point anchor, double t)
    {
        var bob = -2 * Math.Abs(Math.Sin(t * 3));
        Show(_question, Math.Clamp(anchor.X - 7, 0, Side - 16), Math.Clamp(anchor.Y - 10 + bob, 0, Side - 24));
        _questionTilt.Angle = 6 * Math.Sin(t * 2);
    }

    private void DrawZs(Point anchor, double t)
    {
        for (var i = 0; i < _zs.Length; i++)
        {
            var phase = ((t / 2.4) + (i / 3.0)) % 1;
            var z = _zs[i];
            z.Opacity = Math.Sin(Math.PI * phase);
            Show(z, Math.Clamp(anchor.X - 6 + (phase * 10), 0, Side - 14), Math.Clamp(anchor.Y + 18 - (phase * 18), 0, Side - 16));
        }
    }

    private void DrawSparkles(IReadOnlyList<Point> at, double t)
    {
        for (var i = 0; i < _sparkles.Length && i < at.Count; i++)
        {
            var sparkle = _sparkles[i];
            var group = (TransformGroup)sparkle.RenderTransform;
            var scale = (ScaleTransform)group.Children[0];
            scale.ScaleX = scale.ScaleY = 0.6 + (0.5 * Math.Abs(Math.Sin((t * 6) + (i * 1.3))));
            ((RotateTransform)group.Children[1]).Angle = (t * 90) + (i * 30);
            Show(sparkle, Math.Clamp(at[i].X, 7, Side - 7), Math.Clamp(at[i].Y + 4, 7, Side - 7));
        }
    }

    private void DrawHearts(Point anchor)
    {
        for (var i = 0; i < _hearts.Length; i++)
        {
            if (_heartStarted[i] is not { } started)
            {
                continue;
            }

            var p = (_clock.Elapsed - started).TotalSeconds / HeartLife.TotalSeconds;
            if (p >= 1)
            {
                _heartStarted[i] = null;
                continue;
            }

            var heart = _hearts[i];
            var scale = (ScaleTransform)heart.RenderTransform;
            scale.ScaleX = scale.ScaleY = 0.6 + (0.5 * Math.Min(1, p * 3));
            heart.Opacity = p < 0.6 ? 1 : 1 - ((p - 0.6) / 0.4);
            var x = anchor.X + _heartDrift[i] + (3 * Math.Sin(p * 6));
            Show(heart, Math.Clamp(x, 7, Side - 7), Math.Clamp(anchor.Y + 4 - (p * 16), 0, Side - 14));
        }
    }

    private void HideAll()
    {
        foreach (UIElement child in _root.Children)
        {
            child.Visibility = Visibility.Collapsed;
        }
    }

    private static Point At(Point percent) => new(percent.X * Side / 100, percent.Y * Side / 100);

    private static void Show(UIElement element, double left, double top)
    {
        element.Visibility = Visibility.Visible;
        Place(element, left, top);
    }

    private static void Place(UIElement element, double left, double top)
    {
        Canvas.SetLeft(element, left);
        Canvas.SetTop(element, top);
    }

    private static Ellipse Circle(double d) => new() { Width = d, Height = d, Fill = Paper, Stroke = Ink, StrokeThickness = 1 };

    /// <summary>A text glyph as vector paths: a white halo under the ink, readable on any background.</summary>
    private static Canvas Glyph(string text, double size)
    {
        var formatted = new FormattedText(
            text,
            CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Black, FontStretches.Normal),
            size,
            Ink,
            1.0);
        var geometry = Freeze(formatted.BuildGeometry(new Point(0, 0)));
        var canvas = new Canvas { Width = formatted.Width, Height = formatted.Height };
        canvas.Children.Add(new Path { Data = geometry, Fill = Paper, Stroke = Paper, StrokeThickness = 3.5, StrokeLineJoin = PenLineJoin.Round });
        canvas.Children.Add(new Path { Data = geometry, Fill = Ink });
        return canvas;
    }

    private static Geometry Freeze(Geometry geometry)
    {
        geometry.Freeze();
        return geometry;
    }

    private static Brush Frozen(SolidColorBrush brush)
    {
        brush.Freeze();
        return brush;
    }
}
