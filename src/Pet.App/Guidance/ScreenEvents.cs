using Pet.Common.Geometry;
using Pet.Common.Perception;
using Pet.Engine;
using Pet.Perception.Change;
using Pet.Perception.Desktop;
using Pet.Perception.Tracking;

namespace Pet.App.Guidance;

/// <summary>
/// Adapts the perception sensors to the engine's <see cref="IScreenEvents"/>: the M1 <see cref="WindowTracker"/> (WinEvent
/// hooks, already coalesced onto the UI context) and the <see cref="ChangeDetector"/> (hash of a 64 × 36 downsample of the
/// scope area). It adds window titles and process names, drops moves of minimized windows and appearances of windows the
/// scanner would not list (tooltips, hidden helpers), and forwards nothing outside
/// <see cref="Start"/> … <see cref="Stop"/>. The hooks themselves are installed by the shell whenever
/// <see cref="IsStarted"/> (or a debug tool) needs them; <see cref="ActiveChanged"/> tells it when to look again.
/// Use on the UI thread.
/// </summary>
internal sealed class ScreenEvents : IScreenEvents
{
    private readonly ChangeDetector _detector;
    private readonly Func<Scope> _scope;
    private readonly Func<string, string, bool> _excluded;

    /// <summary>Wires the sensors; nothing runs until the engine calls <see cref="Start"/>.</summary>
    /// <param name="tracker">The WinEvent tracker (shared with the debug overlay).</param>
    /// <param name="detector">The change detector (only this adapter starts it).</param>
    /// <param name="scope">The current scope, read on the UI thread when change detection starts.</param>
    /// <param name="excluded">True for (process, title) on the exclusion list: such windows are reported without a title.</param>
    public ScreenEvents(WindowTracker tracker, ChangeDetector detector, Func<Scope> scope, Func<string, string, bool> excluded)
    {
        _detector = detector;
        _scope = scope;
        _excluded = excluded;
        tracker.ForegroundChanged += (_, e) => Forward(ForegroundChanged, e.Hwnd);
        tracker.WindowAppeared += (_, e) =>
        {
            // Tooltips and hidden helper windows show up too; only windows the scanner would list count.
            if (TopLevelWindows.IsListed(e.Hwnd))
            {
                Forward(WindowAppeared, e.Hwnd);
            }
        };
        tracker.WindowGone += (_, e) =>
        {
            // A destroyed window can no longer be described.
            if (IsStarted)
            {
                WindowGone?.Invoke(this, new ScreenWindowEventArgs(e.Hwnd));
            }
        };
        tracker.MenuOpened += (_, e) => Forward(MenuOpened, e.Hwnd);
        tracker.MenuClosed += (_, e) => Forward(MenuClosed, e.Hwnd);
        tracker.DialogOpened += (_, e) => Forward(DialogOpened, e.Hwnd);
        tracker.WindowMinimized += (_, e) => Forward(WindowMinimized, e.Hwnd);
        tracker.WindowMoved += (_, e) =>
        {
            if (IsStarted && !TopLevelWindows.IsMinimized(e.Hwnd))
            {
                WindowMoved?.Invoke(this, new ScreenWindowMovedEventArgs(e.Hwnd, e.Rect));
            }
        };
        detector.Changed += (_, e) =>
        {
            if (IsStarted)
            {
                ScreenChanged?.Invoke(this, new ScreenChangedEventArgs(e.ChangedFraction));
            }
        };
    }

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

    /// <summary>Raised when <see cref="IsStarted"/> or <see cref="IsDetecting"/> changes (the shell syncs the hooks and the indicator).</summary>
    public event EventHandler? ActiveChanged;

    /// <summary>True while the engine wants window events (a session is running).</summary>
    public bool IsStarted { get; private set; }

    /// <summary>True while the change detector samples.</summary>
    public bool IsDetecting => _detector.IsRunning;

    /// <inheritdoc />
    public void Start()
    {
        if (IsStarted)
        {
            return;
        }

        IsStarted = true;
        ActiveChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <inheritdoc />
    public void Stop()
    {
        var wasActive = IsStarted || _detector.IsRunning;
        IsStarted = false;
        _detector.Stop();
        if (wasActive)
        {
            ActiveChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <inheritdoc />
    public void SetChangeDetection(bool enabled)
    {
        var before = _detector.IsRunning;
        if (enabled && IsStarted)
        {
            if (!before)
            {
                // Resolve the scope on every sample (the picked window may move); Win32 lookups are thread-agnostic.
                var scope = _scope();
                _detector.Start(() =>
                {
                    var monitor = TopLevelWindows.PrimaryMonitor().Bounds;
                    return scope.Resolve(monitor, hwnd => TopLevelWindows.Exists(hwnd) ? TopLevelWindows.FrameOf(hwnd) : (PixelRect?)null);
                });
            }
        }
        else
        {
            _detector.Stop();
        }

        if (before != _detector.IsRunning)
        {
            ActiveChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void Forward(EventHandler<ScreenWindowEventArgs>? handler, nint hwnd)
    {
        if (!IsStarted || handler is null)
        {
            return;
        }

        var (title, process) = TopLevelWindows.Describe(hwnd);
        handler(this, new ScreenWindowEventArgs(hwnd, _excluded(process, title) ? string.Empty : title, process, TopLevelWindows.FrameOf(hwnd)));
    }
}
