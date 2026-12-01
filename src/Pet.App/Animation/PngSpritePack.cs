using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Pet.Common.Settings;

namespace Pet.App.Animation;

/// <summary>
/// A character drawn from a folder of prepared PNGs (<see cref="SpritePackFiles"/>; prepared once by
/// <c>tools/Pet.SpriteCli prepare</c>, so nothing is processed here). Each state shows a pose, with a little motion:
/// <list type="bullet">
/// <item><c>Idle</c>: idle, blinking every 3–7 s (the blink-rate option: slow 6–12 s, fast 1.5–3.5 s) for 120 ms when a blink image pairs with it.</item>
/// <item><c>Listening</c>: happy. <c>Thinking</c>: working. <c>Confused</c>: worried. <c>Paused</c>: sleep.</item>
/// <item><c>Moving</c>: drag (the stage mirrors it to face the travel direction).</item>
/// <item><c>Pointing</c>: <c>pointing.png</c> when the pack has one, otherwise wave; mirrored here so the raised hand is on
/// the right (the stage then turns it towards the target). The hand side comes from a <c>_left</c> / <c>_right</c> name
/// suffix, else from the <c>hand</c> anchor; the view's hand anchor is always on the right.</item>
/// <item><c>Celebrate</c>: cheer with a two-hop bounce, then still.</item>
/// <item><c>Annoyed</c>: pout, with a short shake.</item>
/// <item><c>Grooving</c>: happy, bobbing on a steady beat and swaying every other one.</item>
/// </list>
/// A missing pose falls back the way claude-musume does: drag → idle tilted, sleep → blink → idle, wave / cheer → happy,
/// pout → worried, anything else → idle. When a pose has variants, one is picked by weight on each entry and re-picked
/// every 20–40 s (two thirds to four thirds of the variant-interval option, 30 s by default). Pose changes cross-fade over 150 ms; blinks do not. Images load on first use; <c>idle.png</c> loads at
/// once, so a broken pack fails here rather than mid-animation. The figure is drawn at 90 % of the square so a hop never
/// leaves the window; <see cref="AnchorsFor"/> accounts for that.
/// </summary>
public sealed class PngSpritePack : ISpriteSource
{
    private const double Side = SpriteStage.DesignSize;
    private const double Ground = Side * 0.97;

    /// <summary>
    /// The figure fills this share of the square (bottom-aligned), leaving room above the head for the celebrate hop and
    /// the effects: the pet window is exactly the square, so anything above it would be cut off.
    /// </summary>
    private const double Headroom = 0.9;
    private static readonly TimeSpan Fade = TimeSpan.FromMilliseconds(150);
    private static readonly TimeSpan BlinkLength = TimeSpan.FromMilliseconds(120);

    private readonly SpritePackFiles _files;
    private readonly Random _random;
    private readonly bool _fixedVariants;
    private readonly PackBehaviour _behaviour;
    private readonly Dictionary<string, BitmapSource> _images = new(StringComparer.Ordinal);
    private readonly Grid _root = new() { Width = Side, Height = Side };
    private readonly Image _current = NewImage();
    private readonly Image _previous = NewImage();
    private readonly ScaleTransform _flip = new() { CenterX = Side / 2, CenterY = Side / 2 };
    private readonly ScaleTransform _squash = new() { CenterX = Side / 2, CenterY = Ground };
    private readonly RotateTransform _tilt = new() { CenterX = Side / 2, CenterY = Ground };
    private readonly TranslateTransform _move = new();
    private readonly ScaleTransform _previousMirror = new() { CenterX = Side / 2, CenterY = Side / 2 };
    private AnimationState? _state;
    private TimeSpan _lastElapsed;
    private Pose _pose;
    private string _key = "idle";
    private string _shown = string.Empty;
    private TimeSpan _rerollAt;
    private TimeSpan _nextBlink;
    private TimeSpan _fadeFrom;
    private double _previousFlip = 1;

    /// <summary>Loads the pack described by <paramref name="files"/> (it must have <c>idle.png</c>).</summary>
    /// <param name="files">The pack folder's names, weights and anchors.</param>
    /// <param name="random">Variant and blink randomness; a fresh generator when null.</param>
    /// <param name="fixedVariants">Always show each pose's plain image (contact sheets and previews stay repeatable).</param>
    /// <param name="behaviour">Blink rate, variant interval and pointing-hand side; <see cref="PackBehaviour.Default"/> when null.</param>
    /// <exception cref="InvalidOperationException">The pack has no <c>idle.png</c>.</exception>
    public PngSpritePack(SpritePackFiles files, Random? random = null, bool fixedVariants = false, PackBehaviour? behaviour = null)
    {
        if (!files.HasIdle)
        {
            throw new InvalidOperationException($"The sprite pack '{files.Name}' has no idle.png.");
        }

        _files = files;
        _random = random ?? new Random();
        _fixedVariants = fixedVariants;
        _behaviour = behaviour ?? PackBehaviour.Default;
        Load("idle");

        var body = new Grid { Width = Side, Height = Side };
        _previous.RenderTransform = _previousMirror;
        body.Children.Add(_previous);
        body.Children.Add(_current);
        body.RenderTransform = new TransformGroup
        {
            Children = { _flip, _squash, _tilt, _move, new ScaleTransform(Headroom, Headroom, Side / 2, Ground) },
        };
        _root.Children.Add(body);
        _pose = Resolve(AnimationState.Idle);
    }

    /// <summary>The pack's name (its folder).</summary>
    public string Name => _files.Name;

    /// <summary>When the next blink starts, in the current state's time (for contact sheets).</summary>
    public TimeSpan NextBlinkAt => _nextBlink;

    /// <inheritdoc />
    public UIElement View => _root;

    /// <summary>How <paramref name="state"/> is drawn, for reports: the image (its first variant), mirroring and extra tilt.</summary>
    public string Describe(AnimationState state)
    {
        var pose = Resolve(state);
        var key = FirstKey(pose.Name);
        var text = $"{key}.png";
        if (MirrorFor(pose.Name, key))
        {
            text += ", mirrored (its hand is on the left)";
        }

        if (pose.Tilt != 0)
        {
            text += $", tilted {pose.Tilt:0}°";
        }

        return _files.Variants.TryGetValue(pose.Name, out var variants) && variants.Count > 1
            ? $"{text} (+{variants.Count - 1} variant(s))"
            : text;
    }

    /// <inheritdoc />
    public SpriteAnchors AnchorsFor(AnimationState state)
    {
        var pose = state == _state ? _pose : Resolve(state);
        var key = state == _state ? _key : FirstKey(pose.Name);
        var anchors = MirrorFor(pose.Name, key) ? _files.Anchors.Mirrored() : _files.Anchors;
        if (IsPointingPose(pose.Name))
        {
            // The pointing hand is always on the right of the view.
            var hand = _files.Anchors.Hand;
            anchors = anchors with { Hand = new Point(Math.Max(hand.X, 100 - hand.X), hand.Y) };
        }

        // The figure is drawn at Headroom of the square, bottom-centred, so the anchors move with it.
        return anchors.Map(p => new Point(50 + ((p.X - 50) * Headroom), 97 - ((97 - p.Y) * Headroom)));
    }

    /// <inheritdoc />
    public void Render(AnimationState state, TimeSpan elapsed)
    {
        var entered = state != _state || elapsed < _lastElapsed;
        _lastElapsed = elapsed;
        if (entered)
        {
            _state = state;
            _pose = Resolve(state);
            _previous.Visibility = Visibility.Collapsed;
            Choose(PickKey(_pose.Name), elapsed);
            _nextBlink = elapsed + BlinkDelay();
            _rerollAt = elapsed + RerollDelay();
        }
        else if (elapsed >= _rerollAt)
        {
            _rerollAt = elapsed + RerollDelay();
            if (!_fixedVariants && _files.Variants.TryGetValue(_pose.Name, out var variants) && variants.Count > 1)
            {
                Choose(PickKey(_pose.Name), elapsed);
            }
        }

        // Blink: idle only, when a closed-eyes image pairs with the shown one.
        var shown = _key;
        if (state == AnimationState.Idle && _files.BlinkFor(_key) is { } blink && elapsed >= _nextBlink)
        {
            if (elapsed < _nextBlink + BlinkLength)
            {
                shown = blink;
            }
            else
            {
                _nextBlink = elapsed + BlinkDelay();
            }
        }

        Show(shown);
        _flip.ScaleX = MirrorFor(_pose.Name, _key) ? -1 : 1;
        _previousMirror.ScaleX = _previousFlip * _flip.ScaleX;
        var fade = (elapsed - _fadeFrom).TotalMilliseconds / Fade.TotalMilliseconds;
        _previous.Opacity = Math.Clamp(1 - fade, 0, 1);
        if (fade >= 1)
        {
            _previous.Visibility = Visibility.Collapsed;
        }

        Move(state, elapsed.TotalSeconds, _pose.Tilt);
    }

    /// <summary>The pose (and extra tilt) a state is drawn with, after the fall-backs.</summary>
    private Pose Resolve(AnimationState state) => state switch
    {
        AnimationState.Listening or AnimationState.Grooving => new(First("happy")),
        AnimationState.Thinking => new(First("working")),
        AnimationState.Moving => _files.Has("drag") ? new("drag") : new("idle", Tilt: 8),
        AnimationState.Pointing => new(First("pointing", "wave", "happy")),
        AnimationState.Celebrate => new(First("cheer", "happy")),
        AnimationState.Confused => new(First("worried")),
        AnimationState.Paused => new(_files.Has("sleep") ? "sleep" : _files.Images.ContainsKey("blink") ? "blink" : "idle"),
        AnimationState.Annoyed => new(First("pout", "worried")),
        _ => new("idle"),
    };

    private string First(params string[] poses) => poses.FirstOrDefault(_files.Has) ?? "idle";

    private static bool IsPointingPose(string pose) => pose is "pointing" or "wave";

    /// <summary>
    /// A pointing image is mirrored when its hand is on the left: as the user's (or pack.json's) pointing-hand option says,
    /// else by name suffix, else by the hand anchor.
    /// </summary>
    private bool MirrorFor(string pose, string key)
    {
        if (!IsPointingPose(pose))
        {
            return false;
        }

        if (_behaviour.PointingHand != HandSide.Auto)
        {
            return _behaviour.PointingHand == HandSide.Left;
        }

        if (key.EndsWith("_left", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return !key.EndsWith("_right", StringComparison.OrdinalIgnoreCase) && _files.Anchors.Hand.X < 50;
    }

    private string FirstKey(string pose) =>
        pose == "blink" ? "blink" : _files.Variants.TryGetValue(pose, out var variants) ? variants[0].Key : "idle";

    private string PickKey(string pose)
    {
        if (pose == "blink" || _fixedVariants || !_files.Variants.TryGetValue(pose, out var variants) || variants.Count == 1)
        {
            return FirstKey(pose);
        }

        var total = variants.Sum(v => v.Weight);
        var roll = _random.NextDouble() * total;
        foreach (var variant in variants)
        {
            roll -= variant.Weight;
            if (roll < 0)
            {
                return variant.Key;
            }
        }

        return variants[^1].Key;
    }

    /// <summary>Switches to <paramref name="key"/>, cross-fading from the image shown until now.</summary>
    private void Choose(string key, TimeSpan elapsed)
    {
        if (key == _key && _shown.Length > 0)
        {
            return;
        }

        if (_shown.Length > 0)
        {
            _previous.Source = _current.Source;
            _previousFlip = _flip.ScaleX;
            _previous.Visibility = Visibility.Visible;
            _previous.Opacity = 1;
            _fadeFrom = elapsed;
        }

        _key = key;
    }

    private void Show(string key)
    {
        if (key == _shown)
        {
            return;
        }

        _current.Source = Load(key);
        _shown = key;
    }

    private void Move(AnimationState state, double t, double extraTilt)
    {
        var breathe = Math.Sin(t * 2 * Math.PI / 3.4);
        double sx = 1 + (0.006 * breathe), sy = 1 + (0.014 * breathe), tilt = 0, dx = 0, dy = 0;
        switch (state)
        {
            case AnimationState.Moving:
                sx = sy = 1;
                dy = -3 * Math.Abs(Math.Sin(t * 9));
                tilt = 2 * Math.Sin(t * 9);
                break;
            case AnimationState.Pointing when t < 1:
                // A small wiggle on arrival (and again when the pet nudges): "over here".
                tilt = 3 * Math.Sin(t * 14) * (1 - t);
                break;
            case AnimationState.Celebrate when t < 0.7:
                // Two hops, squashing at take-off and landing.
                var phase = t % 0.35 / 0.35;
                var lift = Math.Sin(Math.PI * phase);
                dy = -12 * lift;
                var ground = Math.Pow(1 - lift, 3);
                sx = 1 + (0.05 * ground);
                sy = 1 - (0.05 * ground);
                break;
            case AnimationState.Confused:
                tilt = 2 * Math.Sin(t * 2);
                break;
            case AnimationState.Paused:
                var slow = Math.Sin(t * 1.3);
                sx = 1 + (0.004 * slow);
                sy = 1 + (0.012 * slow);
                break;
            case AnimationState.Annoyed when t < 0.4:
                dx = 1.5 * Math.Sin(t * 60) * (1 - (t / 0.4));
                break;
            case AnimationState.Grooving:
                // A bob on every beat (about 110 a minute), squashing a little at the bottom, and a sway every other one.
                var beat = Math.Abs(Math.Sin(t * Math.PI * 110 / 60));
                dy = -4 * beat;
                sx = 1 + (0.025 * (1 - beat));
                sy = 1 - (0.025 * (1 - beat));
                tilt = 3 * Math.Sin(t * Math.PI * 110 / 120);
                break;
        }

        _squash.ScaleX = sx;
        _squash.ScaleY = sy;
        _tilt.Angle = tilt + extraTilt;
        _move.X = dx;
        _move.Y = dy;
    }

    private BitmapSource Load(string key)
    {
        if (_images.TryGetValue(key, out var cached))
        {
            return cached;
        }

        var path = _files.Images.TryGetValue(key, out var p) ? p : _files.Images["idle"];
        var bitmap = new BitmapImage();
        using (var stream = File.OpenRead(path))
        {
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            bitmap.StreamSource = stream;
            bitmap.EndInit();
        }

        bitmap.Freeze();
        _images[key] = bitmap;
        return bitmap;
    }

    private TimeSpan BlinkDelay() => Between(_behaviour.BlinkSeconds);

    private TimeSpan RerollDelay() => Between(_behaviour.VariantRange);

    private TimeSpan Between((double Min, double Max) seconds) => TimeSpan.FromSeconds(seconds.Min + (_random.NextDouble() * (seconds.Max - seconds.Min)));

    private static Image NewImage()
    {
        var image = new Image { Width = Side, Height = Side, Stretch = Stretch.Uniform };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        return image;
    }

    /// <summary>A pose to show: its name and an extra tilt in degrees (drag shown with the idle image).</summary>
    private readonly record struct Pose(string Name, double Tilt = 0);
}
