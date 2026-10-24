using Pet.Common.Geometry;

namespace Pet.Engine;

/// <summary>A window-level screen event.</summary>
/// <param name="hwnd">The window.</param>
/// <param name="title">Its title (empty when unknown, for example after it was destroyed).</param>
/// <param name="process">Its process name (empty when unknown).</param>
/// <param name="rect">Its visible frame, physical pixels (empty when unknown).</param>
public sealed class ScreenWindowEventArgs(nint hwnd, string title = "", string process = "", PixelRect rect = default) : EventArgs
{
    /// <summary>Its visible frame, physical pixels (empty when unknown, for example after it was destroyed).</summary>
    public PixelRect Rect { get; } = rect;


    /// <summary>The window.</summary>
    public nint Hwnd { get; } = hwnd;

    /// <summary>Its title (may be empty).</summary>
    public string Title { get; } = title;

    /// <summary>Its process name (may be empty).</summary>
    public string Process { get; } = process;
}

/// <summary>A top-level window moved or was resized.</summary>
/// <param name="hwnd">The window.</param>
/// <param name="rect">Its new visible frame, physical pixels.</param>
public sealed class ScreenWindowMovedEventArgs(nint hwnd, PixelRect rect) : EventArgs
{
    /// <summary>The window.</summary>
    public nint Hwnd { get; } = hwnd;

    /// <summary>Its new visible frame, physical pixels.</summary>
    public PixelRect Rect { get; } = rect;
}

/// <summary>The pixels of the watched area changed noticeably.</summary>
/// <param name="changedFraction">Fraction (0–1) of the watched area that changed.</param>
public sealed class ScreenChangedEventArgs(double changedFraction) : EventArgs
{
    /// <summary>Fraction (0–1) of the watched area that changed.</summary>
    public double ChangedFraction { get; } = changedFraction;
}

/// <summary>
/// The engine's light sensors between observations (plan sections 4.3 and 4.5): window events and local change
/// detection. Implemented by the shell over WinEvent hooks and a hash of a tiny downsample; the engine never knows
/// either exists. Events are raised on the engine's context, already coalesced.
/// <para>
/// Nothing is raised outside <see cref="Start"/> … <see cref="Stop"/>, and <see cref="ScreenChanged"/> only while change
/// detection is on. <see cref="Stop"/> takes effect at once: no event or sample from before it is processed afterwards.
/// </para>
/// </summary>
public interface IScreenEvents
{
    /// <summary>The foreground window changed.</summary>
    event EventHandler<ScreenWindowEventArgs>? ForegroundChanged;

    /// <summary>A top-level window moved or was resized (not raised while it is minimized).</summary>
    event EventHandler<ScreenWindowMovedEventArgs>? WindowMoved;

    /// <summary>A top-level window was shown.</summary>
    event EventHandler<ScreenWindowEventArgs>? WindowAppeared;

    /// <summary>A window was destroyed.</summary>
    event EventHandler<ScreenWindowEventArgs>? WindowGone;

    /// <summary>A popup menu opened.</summary>
    event EventHandler<ScreenWindowEventArgs>? MenuOpened;

    /// <summary>A popup menu closed.</summary>
    event EventHandler<ScreenWindowEventArgs>? MenuClosed;

    /// <summary>A dialog opened.</summary>
    event EventHandler<ScreenWindowEventArgs>? DialogOpened;

    /// <summary>A window started minimizing.</summary>
    event EventHandler<ScreenWindowEventArgs>? WindowMinimized;

    /// <summary>The watched area's pixels changed (only while change detection is on).</summary>
    event EventHandler<ScreenChangedEventArgs>? ScreenChanged;

    /// <summary>Starts watching window events (the engine calls it when a session starts running).</summary>
    void Start();

    /// <summary>Stops everything at once: window events and change detection (Pause, Stop, Hide, Idle).</summary>
    void Stop();

    /// <summary>Turns local change detection on or off (the engine turns it on only while Waiting). Ignored while stopped.</summary>
    void SetChangeDetection(bool enabled);
}

/// <summary>No sensors: the engine then relies on Done alone (tools and hosts without a desktop).</summary>
public sealed class NoScreenEvents : IScreenEvents
{
    /// <summary>The shared instance.</summary>
    public static NoScreenEvents Instance { get; } = new();

#pragma warning disable CS0067 // Never raised by design.
    /// <inheritdoc />
    public event EventHandler<ScreenWindowEventArgs>? ForegroundChanged;

    /// <inheritdoc />
    public event EventHandler<ScreenWindowMovedEventArgs>? WindowMoved;

    /// <inheritdoc />
    public event EventHandler<ScreenWindowEventArgs>? WindowAppeared;

    /// <inheritdoc />
    public event EventHandler<ScreenWindowEventArgs>? WindowGone;

    /// <inheritdoc />
    public event EventHandler<ScreenWindowEventArgs>? MenuOpened;

    /// <inheritdoc />
    public event EventHandler<ScreenWindowEventArgs>? MenuClosed;

    /// <inheritdoc />
    public event EventHandler<ScreenWindowEventArgs>? DialogOpened;

    /// <inheritdoc />
    public event EventHandler<ScreenWindowEventArgs>? WindowMinimized;

    /// <inheritdoc />
    public event EventHandler<ScreenChangedEventArgs>? ScreenChanged;
#pragma warning restore CS0067

    /// <inheritdoc />
    public void Start()
    {
    }

    /// <inheritdoc />
    public void Stop()
    {
    }

    /// <inheritdoc />
    public void SetChangeDetection(bool enabled)
    {
    }
}
