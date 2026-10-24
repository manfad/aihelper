using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Accessibility;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Pet.Perception.Interop;

/// <summary>What a filtered WinEvent means for the tracker.</summary>
internal enum TrackedEvent
{
    Foreground,
    Moved,
    Appeared,
    Gone,
    Minimized,
    MenuOpened,
    MenuClosed,
    DialogOpened,
}

/// <summary>
/// One out-of-context WinEvent hook per event of interest (<c>WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS</c>),
/// filtered down to top-level window events. Separate hooks rather than one range keep chatty events such as
/// focus and value changes from being marshalled into this process at all.
/// The callback delegate is stored in a field so the garbage collector never frees it while hooks exist.
/// Install and uninstall on the same thread, which must pump messages.
/// </summary>
internal sealed class WinEventHooks
{
    private static readonly uint[] Events =
    [
        PInvoke.EVENT_SYSTEM_FOREGROUND,
        PInvoke.EVENT_SYSTEM_MENUPOPUPSTART,
        PInvoke.EVENT_SYSTEM_MENUPOPUPEND,
        PInvoke.EVENT_SYSTEM_DIALOGSTART,
        PInvoke.EVENT_SYSTEM_MINIMIZESTART,
        PInvoke.EVENT_OBJECT_SHOW,
        PInvoke.EVENT_OBJECT_DESTROY,
        PInvoke.EVENT_OBJECT_LOCATIONCHANGE,
    ];

    private readonly Action<TrackedEvent, nint> _sink;
    private readonly WINEVENTPROC _callback;
    private readonly List<HWINEVENTHOOK> _hooks = [];

    public WinEventHooks(Action<TrackedEvent, nint> sink)
    {
        _sink = sink;
        _callback = OnEvent;
    }

    public bool IsInstalled => _hooks.Count > 0;

    public void Install()
    {
        if (IsInstalled)
        {
            return;
        }

        foreach (var id in Events)
        {
            var hook = PInvoke.SetWinEventHook(
                id, id, HMODULE.Null, _callback, 0, 0,
                PInvoke.WINEVENT_OUTOFCONTEXT | PInvoke.WINEVENT_SKIPOWNPROCESS);
            if (!hook.IsNull)
            {
                _hooks.Add(hook);
            }
        }
    }

    public void Uninstall()
    {
        foreach (var hook in _hooks)
        {
            PInvoke.UnhookWinEvent(hook);
        }

        _hooks.Clear();
    }

    private void OnEvent(HWINEVENTHOOK hook, uint id, HWND hwnd, int idObject, int idChild, uint thread, uint time)
    {
        if (hwnd.IsNull)
        {
            return;
        }

        var isWindowObject = idObject == (int)OBJECT_IDENTIFIER.OBJID_WINDOW && idChild == (int)PInvoke.CHILDID_SELF;
        TrackedEvent? kind = id switch
        {
            PInvoke.EVENT_SYSTEM_FOREGROUND => TrackedEvent.Foreground,
            PInvoke.EVENT_SYSTEM_MENUPOPUPSTART => TrackedEvent.MenuOpened,
            PInvoke.EVENT_SYSTEM_MENUPOPUPEND => TrackedEvent.MenuClosed,
            PInvoke.EVENT_SYSTEM_DIALOGSTART => TrackedEvent.DialogOpened,
            PInvoke.EVENT_SYSTEM_MINIMIZESTART => TrackedEvent.Minimized,
            PInvoke.EVENT_OBJECT_SHOW when isWindowObject && IsTopLevel(hwnd) => TrackedEvent.Appeared,
            PInvoke.EVENT_OBJECT_LOCATIONCHANGE when isWindowObject && IsTopLevel(hwnd) => TrackedEvent.Moved,

            // A destroyed window can no longer be asked whether it was top-level; consumers filter by handle.
            PInvoke.EVENT_OBJECT_DESTROY when isWindowObject => TrackedEvent.Gone,
            _ => null,
        };

        if (kind is { } tracked)
        {
            _sink(tracked, hwnd);
        }
    }

    private static bool IsTopLevel(HWND hwnd) => Win32.GetRoot(hwnd) == (nint)hwnd;
}
