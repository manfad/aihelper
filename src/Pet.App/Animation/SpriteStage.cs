using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Pet.App.Animation;

/// <summary>
/// The character as the pet window shows it: any <see cref="ISpriteSource"/> (a pack) with the <see cref="EffectsLayer"/>
/// composed over it, both on one <see cref="DesignSize"/> square. The stage owns what is the same for every pack:
/// <list type="bullet">
/// <item>Facing: it mirrors the pack's pose when the pet faces left and hands the effects the mirrored anchors (the
/// effect shapes stay unmirrored, so text reads the right way round).</item>
/// <item>Reactions to the user's hand: a squash-and-bounce on a click (<see cref="Squash"/>), a lean with the drag speed
/// (<see cref="DragVelocity"/>) and a settle bounce on a drop (<see cref="Settle"/>).</item>
/// </list>
/// The pack can be swapped while the pet runs. The stage is itself an <see cref="ISpriteSource"/>, so the player drives it
/// like any pack.
/// </summary>
public sealed class SpriteStage : ISpriteSource
{
    /// <summary>The edge of the design square every pack draws on, in DIPs; the pet window scales it to the S / M / L size.</summary>
    public const double DesignSize = 128;

    private const double Ground = DesignSize * 0.97;
    private static readonly TimeSpan SquashLength = TimeSpan.FromSeconds(0.7);
    private static readonly TimeSpan SettleLength = TimeSpan.FromSeconds(0.8);

    /// <summary>How long <see cref="Depart"/> takes: the hop, then the shrink into the floor and the fade.</summary>
    public static readonly TimeSpan DepartLength = TimeSpan.FromSeconds(0.75);

    private readonly Grid _root = new() { Width = DesignSize, Height = DesignSize, Background = Brushes.Transparent };
    private readonly ContentPresenter _pose = new();
    private readonly ScaleTransform _mirror = new() { CenterX = DesignSize / 2, CenterY = DesignSize / 2 };
    private readonly ScaleTransform _react = new() { CenterX = DesignSize / 2, CenterY = Ground };
    private readonly RotateTransform _lean = new() { CenterX = DesignSize / 2, CenterY = Ground };
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private ISpriteSource _source;
    private AnimationState _state;
    private TimeSpan _elapsed;
    private bool _facingLeft;
    private TimeSpan? _squashedAt;
    private TimeSpan? _settledAt;
    private TimeSpan? _departedAt;
    private double _velocity;
    private TimeSpan _velocityAt;

    /// <summary>Creates the stage around <paramref name="source"/>.</summary>
    public SpriteStage(ISpriteSource source)
    {
        _source = source;
        _pose.RenderTransform = new TransformGroup { Children = { _mirror, _react, _lean } };
        _pose.Content = source.View;
        _root.Children.Add(_pose);
        _root.Children.Add(Effects.View);
    }

    /// <summary>The effects drawn over the pack (hearts are started from outside).</summary>
    public EffectsLayer Effects { get; } = new();

    /// <summary>The pack shown; setting it swaps the character at once.</summary>
    public ISpriteSource Source
    {
        get => _source;
        set
        {
            _source = value;
            _pose.Content = value.View;
            Render(_state, _elapsed);
        }
    }

    /// <summary>True when the character faces left: the pose is mirrored, the effect anchors follow.</summary>
    public bool FacingLeft
    {
        get => _facingLeft;
        set
        {
            _facingLeft = value;
            _mirror.ScaleX = value ? -1 : 1;
            Effects.Render(_state, _elapsed, AnchorsFor(_state));
        }
    }

    /// <summary>
    /// The horizontal drag speed in physical pixels per second (the last one is kept after a drop): the body leans
    /// against it, up to 8°, and straightens within a third of a second once the hand stops moving.
    /// </summary>
    public double DragVelocity
    {
        get => _velocity;
        set
        {
            _velocity = value;
            _velocityAt = _clock.Elapsed;
        }
    }

    /// <inheritdoc />
    public UIElement View => _root;

    /// <summary>A click: squash down and bounce back over 0.7 s.</summary>
    public void Squash() => _squashedAt = _clock.Elapsed;

    /// <summary>A drop: a smaller settling bounce over 0.8 s.</summary>
    public void Settle() => _settledAt = _clock.Elapsed;

    /// <summary>
    /// Leaving (quit): a little hop, then the character shrinks into the floor and fades, over <see cref="DepartLength"/>.
    /// It stays gone afterwards; the pack is not consulted, so every character leaves the same way.
    /// </summary>
    public void Depart() => _departedAt ??= _clock.Elapsed;

    /// <summary>The pack's anchors for <paramref name="state"/>, mirrored when the pet faces left (the stage's own coordinates).</summary>
    public SpriteAnchors AnchorsFor(AnimationState state)
    {
        var anchors = _source.AnchorsFor(state);
        return _facingLeft ? anchors.Mirrored() : anchors;
    }

    /// <inheritdoc />
    public void Render(AnimationState state, TimeSpan elapsed)
    {
        _state = state;
        _elapsed = elapsed;
        _source.Render(state, elapsed);
        Effects.Render(state, elapsed, AnchorsFor(state));
        React();
    }

    private void React()
    {
        var now = _clock.Elapsed;

        // Damped bounces: a click squashes harder than a drop settles.
        double sx = 1, sy = 1;
        if (_squashedAt is { } squashed && now - squashed < SquashLength)
        {
            var t = (now - squashed).TotalSeconds;
            var s = Math.Exp(-t * 7) * Math.Cos(t * 22);
            sx += 0.08 * s;
            sy -= 0.12 * s;
        }

        if (_settledAt is { } settled && now - settled < SettleLength)
        {
            var t = (now - settled).TotalSeconds;
            var s = Math.Exp(-t * 6) * Math.Cos(t * 18);
            sx += 0.05 * s;
            sy -= 0.08 * s;
        }

        // Leaving: a stretch-up hop for the first third, then an ease-in shrink to nothing (the scale is centred on the
        // feet, so the body sinks into the floor) while the whole stage, effects included, fades.
        var opacity = 1.0;
        if (_departedAt is { } departed)
        {
            var t = Math.Clamp((now - departed) / DepartLength, 0, 1);
            if (t < 0.3)
            {
                var u = Math.Sin(Math.PI * t / 0.3);
                sx *= 1 - 0.06 * u;
                sy *= 1 + 0.12 * u;
            }
            else
            {
                var v = (t - 0.3) / 0.7;
                var shrink = 1 - v * v;
                sx *= shrink;
                sy *= shrink;
                opacity = 1 - v;
            }
        }

        _react.ScaleX = sx;
        _react.ScaleY = sy;
        _root.Opacity = opacity;

        // Lean against the drag (as claude-musume does). The speed arrives smoothed; when the hand rests or lets go the
        // lean fades within a third of a second, so it never snaps.
        var rest = Math.Exp(-(now - _velocityAt).TotalSeconds * 8);
        _lean.Angle = Math.Clamp(-_velocity * rest * 0.012, -8, 8);
    }
}
