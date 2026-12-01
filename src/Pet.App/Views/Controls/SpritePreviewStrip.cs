using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Pet.App.Animation;

namespace Pet.App.Views.Controls;

/// <summary>
/// A row of small live previews of one character, one per animation state, each a <see cref="SpriteStage"/> (pack +
/// effects) animating on its own loop while the strip is on screen. Short states (celebrate, pointing, annoyed) start
/// over every few seconds so their entry motion keeps showing. Decorative: not focusable, no input.
/// </summary>
public sealed class SpritePreviewStrip : WrapPanel
{
    private const double Edge = 58;

    private static readonly (AnimationState State, string Label, double Loop)[] States =
    [
        (AnimationState.Idle, "Idle", 0),
        (AnimationState.Listening, "Listening", 0),
        (AnimationState.Thinking, "Thinking", 0),
        (AnimationState.Moving, "Moving", 0),
        (AnimationState.Pointing, "Pointing", 3),
        (AnimationState.Celebrate, "Celebrate", 2.4),
        (AnimationState.Confused, "Confused", 0),
        (AnimationState.Paused, "Paused", 0),
        (AnimationState.Annoyed, "Annoyed", 2.5),
        (AnimationState.Grooving, "Grooving", 0),
    ];

    private readonly DispatcherTimer _timer = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(50) };
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly List<(SpriteStage Stage, AnimationState State, double Loop)> _previews = [];
    private string? _pack;

    /// <summary>Creates the strip; it animates only while loaded.</summary>
    public SpritePreviewStrip()
    {
        Focusable = false;
        _timer.Tick += (_, _) => RenderAll();
        Loaded += (_, _) => _timer.Start();
        Unloaded += (_, _) => _timer.Stop();
    }

    /// <summary>The character shown (a name from <see cref="SpritePacks.Available"/>).</summary>
    public string? Pack
    {
        get => _pack;
        set
        {
            if (string.Equals(value, _pack, StringComparison.OrdinalIgnoreCase) && Children.Count > 0)
            {
                return;
            }

            _pack = value;
            Build();
        }
    }

    private void Build()
    {
        Children.Clear();
        _previews.Clear();
        foreach (var (state, label, loop) in States)
        {
            var stage = new SpriteStage(SpritePacks.Load(_pack).Source);
            var host = new ContentPresenter
            {
                Content = stage.View,
                Width = SpriteStage.DesignSize,
                Height = SpriteStage.DesignSize,
                LayoutTransform = new ScaleTransform(Edge / SpriteStage.DesignSize, Edge / SpriteStage.DesignSize),
            };
            var cell = new StackPanel { Margin = new Thickness(0, 0, 6, 6), Width = Edge + 4 };
            cell.Children.Add(new Border { Width = Edge, Height = Edge, ClipToBounds = true, Child = host });
            cell.Children.Add(new TextBlock { Text = label, FontSize = 10, Opacity = 0.75, HorizontalAlignment = HorizontalAlignment.Center });
            Children.Add(cell);
            _previews.Add((stage, state, loop));
            stage.Render(state, TimeSpan.Zero);
        }

        RenderAll();
    }

    private void RenderAll()
    {
        var t = _clock.Elapsed.TotalSeconds;
        foreach (var (stage, state, loop) in _previews)
        {
            stage.Render(state, TimeSpan.FromSeconds(loop > 0 ? t % loop : t));
        }
    }
}
