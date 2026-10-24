using System.Windows;
using Pet.Common.Geometry;

namespace Pet.App.Interop;

/// <summary>
/// The app's own top-level windows (pet, bubble, indicator, overlays, settings, consent) in one place, for the two things
/// that apply to all of them: whether the OS leaves them out of screenshots and recordings
/// (<c>Settings → Privacy → Hide the pet from screenshots</c>), and which screen rectangles the frame pipeline must black
/// out before a frame goes anywhere. Windows register once and are forgotten when they close. UI thread only.
/// </summary>
internal static class OwnWindows
{
    private static readonly List<Entry> Windows = [];
    private static bool _hiddenFromCapture;

    /// <summary>Whether the OS currently leaves the registered windows out of screenshots and recordings.</summary>
    public static bool HiddenFromCapture => _hiddenFromCapture;

    /// <summary>Registers <paramref name="window"/>: it follows <see cref="HiddenFromCapture"/> from now on.</summary>
    /// <param name="window">The window.</param>
    /// <param name="coversScreen">
    /// The window is a full-monitor transparent layer (an overlay): it is not added to <see cref="VisibleRects"/>, because
    /// blacking out its rectangle would black out the whole screen. Everything else is.
    /// </param>
    public static void Register(Window window, bool coversScreen = false)
    {
        Windows.Add(new Entry(window, coversScreen));
        window.Closed += (_, _) => Windows.RemoveAll(e => e.Window == window);
        window.SourceInitialized += (_, _) => Apply(window);
        Apply(window);
    }

    /// <summary>Turns the exclusion from screenshots and recordings on or off for every registered window, live.</summary>
    public static void SetHiddenFromCapture(bool hidden)
    {
        if (hidden == _hiddenFromCapture)
        {
            return;
        }

        _hiddenFromCapture = hidden;
        foreach (var entry in Windows)
        {
            Apply(entry.Window);
        }
    }

    /// <summary>
    /// Screen rectangles (physical pixels) of the visible registered windows that the frame pipeline blacks out. This is
    /// what keeps the pet out of frames sent to a model whatever <see cref="HiddenFromCapture"/> says.
    /// </summary>
    public static IReadOnlyCollection<PixelRect> VisibleRects() =>
        [.. Windows.Where(e => !e.CoversScreen && e.Window.IsVisible).Select(e => NativeWindow.GetRect(NativeWindow.HandleOf(e.Window)))];

    private static void Apply(Window window)
    {
        var hwnd = NativeWindow.HandleOf(window);
        if (hwnd != 0)
        {
            NativeWindow.SetHiddenFromCapture(hwnd, _hiddenFromCapture);
        }
    }

    private sealed record Entry(Window Window, bool CoversScreen);
}
