using Pet.Common.Geometry;
using Pet.Perception.Interop;

namespace Pet.Perception.Tracking;

/// <summary>A window-related event from <see cref="WindowTracker"/>.</summary>
public class WindowEventArgs(nint hwnd) : EventArgs
{
    /// <summary>The window the event is about.</summary>
    public nint Hwnd { get; } = hwnd;
}

/// <summary>A top-level window moved or was resized.</summary>
public sealed class WindowMovedEventArgs(nint hwnd, PixelRect rect) : WindowEventArgs(hwnd)
{
    /// <summary>The window's new visible frame in physical pixels.</summary>
    public PixelRect Rect { get; } = rect;
}

/// <summary>
/// Watches top-level windows through out-of-context WinEvent hooks (plan section 4.3): foreground changes, moves,
/// windows appearing and going away, menus, dialogs and minimizing. Events from this process are skipped. Bursts are
/// coalesced into one batch per <c>coalesce</c> window (default 100 ms, latest state per window), then raised on the
/// consumer's <see cref="SynchronizationContext"/>. It also remembers recently appeared windows for the scanner.
/// <para>
/// Hooks exist only between <see cref="Start"/> and <see cref="Stop"/>. Call both (and <see cref="Dispose"/>) on one
/// thread that runs a message loop, such as the WPF UI thread: out-of-context callbacks are delivered through it.
/// </para>
/// </summary>
public sealed class WindowTracker : IDisposable
{
    private readonly SynchronizationContext _consumer;
    private readonly TimeSpan _coalesce;
    private readonly WinEventHooks _hooks;
    private readonly object _lock = new();
    private readonly List<(TrackedEvent Kind, nint Hwnd)> _pending = [];
    private readonly Dictionary<nint, DateTimeOffset> _appeared = [];
    private readonly Timer _flush;
    private bool _flushArmed;
    private nint _lastForeground;

    /// <summary>Creates a stopped tracker that raises its events on <paramref name="consumer"/>.</summary>
    public WindowTracker(SynchronizationContext consumer, TimeSpan? coalesce = null)
    {
        _consumer = consumer;
        _coalesce = coalesce ?? TimeSpan.FromMilliseconds(100);
        _hooks = new WinEventHooks(OnWinEvent);
        _flush = new Timer(_ => Flush());
    }

    /// <summary>The foreground changed to another app's window.</summary>
    public event EventHandler<WindowEventArgs>? ForegroundChanged;

    /// <summary>A top-level window moved or was resized.</summary>
    public event EventHandler<WindowMovedEventArgs>? WindowMoved;

    /// <summary>A top-level window was shown.</summary>
    public event EventHandler<WindowEventArgs>? WindowAppeared;

    /// <summary>A window was destroyed (consumers ignore handles they do not know).</summary>
    public event EventHandler<WindowEventArgs>? WindowGone;

    /// <summary>A window started minimizing.</summary>
    public event EventHandler<WindowEventArgs>? WindowMinimized;

    /// <summary>A popup menu opened.</summary>
    public event EventHandler<WindowEventArgs>? MenuOpened;

    /// <summary>A popup menu closed.</summary>
    public event EventHandler<WindowEventArgs>? MenuClosed;

    /// <summary>A dialog opened.</summary>
    public event EventHandler<WindowEventArgs>? DialogOpened;

    /// <summary>True while the hooks are installed.</summary>
    public bool IsRunning => _hooks.IsInstalled;

    /// <summary>The last foreground window of another app seen while running (zero if none).</summary>
    public nint LastForeground
    {
        get
        {
            lock (_lock)
            {
                return _lastForeground;
            }
        }
    }

    /// <summary>Installs the hooks. No-op when already running.</summary>
    public void Start() => _hooks.Install();

    /// <summary>Removes the hooks and drops pending events and history. No-op when stopped.</summary>
    public void Stop()
    {
        _hooks.Uninstall();
        lock (_lock)
        {
            _pending.Clear();
            _appeared.Clear();
            _lastForeground = 0;
            _flushArmed = false;
        }

        _flush.Change(Timeout.Infinite, Timeout.Infinite);
    }

    /// <summary>Top-level windows (menus, dialogs, new windows) that appeared within <paramref name="maxAge"/>.</summary>
    public IReadOnlySet<nint> RecentlyAppeared(TimeSpan maxAge)
    {
        var cutoff = DateTimeOffset.Now - maxAge;
        lock (_lock)
        {
            return _appeared.Where(p => p.Value >= cutoff).Select(p => p.Key).ToHashSet();
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        Stop();
        _flush.Dispose();
    }

    /// <summary>Runs on the hook thread for every event; must stay cheap.</summary>
    private void OnWinEvent(TrackedEvent kind, nint hwnd)
    {
        lock (_lock)
        {
            switch (kind)
            {
                case TrackedEvent.Foreground:
                    _lastForeground = hwnd;
                    break;
                case TrackedEvent.Appeared or TrackedEvent.MenuOpened or TrackedEvent.DialogOpened:
                    _appeared[Win32.GetRoot(hwnd) is var root && root != 0 ? root : hwnd] = DateTimeOffset.Now;
                    break;
                case TrackedEvent.Gone:
                    _appeared.Remove(hwnd);
                    break;
            }

            // Coalesce: one entry per (kind, window). Moves carry no data; the rectangle is read fresh when raised.
            if (!_pending.Contains((kind, hwnd)))
            {
                _pending.Add((kind, hwnd));
            }

            if (_flushArmed)
            {
                return;
            }

            _flushArmed = true;
        }

        _flush.Change(_coalesce, Timeout.InfiniteTimeSpan);
    }

    private void Flush()
    {
        (TrackedEvent Kind, nint Hwnd)[] batch;
        lock (_lock)
        {
            batch = [.. _pending];
            _pending.Clear();
            _flushArmed = false;
        }

        if (batch.Length > 0)
        {
            _consumer.Post(_ => Raise(batch), null);
        }
    }

    private void Raise((TrackedEvent Kind, nint Hwnd)[] batch)
    {
        if (!IsRunning)
        {
            return;
        }

        foreach (var (kind, hwnd) in batch)
        {
            switch (kind)
            {
                case TrackedEvent.Foreground:
                    ForegroundChanged?.Invoke(this, new WindowEventArgs(hwnd));
                    break;
                case TrackedEvent.Moved:
                    var rect = Win32.IsWindow(hwnd) ? Win32.GetFrameBounds(hwnd) : default;
                    if (!rect.IsEmpty)
                    {
                        WindowMoved?.Invoke(this, new WindowMovedEventArgs(hwnd, rect));
                    }

                    break;
                case TrackedEvent.Appeared:
                    WindowAppeared?.Invoke(this, new WindowEventArgs(hwnd));
                    break;
                case TrackedEvent.Gone:
                    WindowGone?.Invoke(this, new WindowEventArgs(hwnd));
                    break;
                case TrackedEvent.Minimized:
                    WindowMinimized?.Invoke(this, new WindowEventArgs(hwnd));
                    break;
                case TrackedEvent.MenuOpened:
                    MenuOpened?.Invoke(this, new WindowEventArgs(hwnd));
                    break;
                case TrackedEvent.MenuClosed:
                    MenuClosed?.Invoke(this, new WindowEventArgs(hwnd));
                    break;
                case TrackedEvent.DialogOpened:
                    DialogOpened?.Invoke(this, new WindowEventArgs(hwnd));
                    break;
            }
        }
    }
}
