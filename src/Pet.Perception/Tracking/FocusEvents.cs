using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Accessibility;

namespace Pet.Perception.Tracking;

/// <summary>
/// Raises <see cref="FocusChanged"/> when keyboard focus moves in another app (an out-of-context
/// <c>EVENT_OBJECT_FOCUS</c> hook, own process skipped), coalesced to one event per 150 ms burst and raised on the
/// consumer's <see cref="SynchronizationContext"/>. Used only for the password-field auto-pause (plan section 7), and
/// only while a session runs: focus events are chatty, so the hook exists only between <see cref="Start"/> and
/// <see cref="Stop"/>. Call both on a thread that runs a message loop (the WPF UI thread).
/// </summary>
public sealed class FocusEvents : IDisposable
{
    private static readonly TimeSpan Coalesce = TimeSpan.FromMilliseconds(150);

    private readonly SynchronizationContext _consumer;
    private readonly WINEVENTPROC _callback;
    private readonly Timer _flush;
    private HWINEVENTHOOK _hook;

    /// <summary>Creates a stopped watcher that raises its event on <paramref name="consumer"/>.</summary>
    public FocusEvents(SynchronizationContext consumer)
    {
        _consumer = consumer;
        _callback = OnEvent;
        _flush = new Timer(_ => _consumer.Post(_ => Raise(), null));
    }

    /// <summary>Focus moved to another element of another app.</summary>
    public event EventHandler? FocusChanged;

    /// <summary>True while the hook is installed.</summary>
    public bool IsRunning => !_hook.IsNull;

    /// <summary>Installs the hook. No-op when running.</summary>
    public void Start()
    {
        if (IsRunning)
        {
            return;
        }

        _hook = PInvoke.SetWinEventHook(
            PInvoke.EVENT_OBJECT_FOCUS, PInvoke.EVENT_OBJECT_FOCUS, HMODULE.Null, _callback, 0, 0,
            PInvoke.WINEVENT_OUTOFCONTEXT | PInvoke.WINEVENT_SKIPOWNPROCESS);
    }

    /// <summary>Removes the hook and drops a pending event. No-op when stopped.</summary>
    public void Stop()
    {
        if (IsRunning)
        {
            PInvoke.UnhookWinEvent(_hook);
            _hook = default;
        }

        _flush.Change(Timeout.Infinite, Timeout.Infinite);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        Stop();
        _flush.Dispose();
    }

    private void OnEvent(HWINEVENTHOOK hook, uint id, HWND hwnd, int idObject, int idChild, uint thread, uint time) =>
        _flush.Change(Coalesce, Timeout.InfiniteTimeSpan);

    private void Raise()
    {
        if (IsRunning)
        {
            FocusChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}
