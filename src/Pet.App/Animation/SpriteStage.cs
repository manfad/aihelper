using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Pet.App.Animation;

/// <summary>
/// The character as the pet window shows it: any <see cref="ISpriteSource"/> (a pack) with the <see cref="EffectsLayer"/>
/// composed over it, both on one <see cref="DesignSize"/> square. The stage owns the facing: it mirrors the pack's pose
/// when the pet faces left and hands the effects the mirrored anchors (the effect shapes stay unmirrored). The pack can be
/// swapped while the pet runs. It is itself an <see cref="ISpriteSource"/>, so the player drives it like any pack.
/// </summary>
public sealed class SpriteStage : ISpriteSource
{
    /// <summary>The edge of the design square every pack draws on, in DIPs; the pet window scales it to the S / M / L size.</summary>
    public const double DesignSize = 128;

    private readonly Grid _root = new() { Width = DesignSize, Height = DesignSize, Background = Brushes.Transparent };
    private readonly ContentPresenter _pose = new() { RenderTransformOrigin = new Point(0.5, 0.5) };
    private readonly ScaleTransform _mirror = new();
    private ISpriteSource _source;
    private AnimationState _state;
    private TimeSpan _elapsed;
    private bool _facingLeft;

    /// <summary>Creates the stage around <paramref name="source"/>.</summary>
    public SpriteStage(ISpriteSource source)
    {
        _source = source;
        _pose.RenderTransform = _mirror;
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

    /// <inheritdoc />
    public UIElement View => _root;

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
    }
}
