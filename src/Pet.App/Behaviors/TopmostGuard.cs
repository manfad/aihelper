using System.Windows;
using System.Windows.Threading;
using Pet.App.Interop;

namespace Pet.App.Behaviors;

/// <summary>
/// Other apps can push a topmost window down (e.g. by making themselves topmost and then not). Every
/// <c>interval</c> this checks whether a visible non-topmost window sits above each guarded window and,
/// if so, re-asserts <c>HWND_TOPMOST</c> without activating it.
/// </summary>
internal sealed class TopmostGuard : IDisposable
{
    private readonly Window[] _windows;
    private readonly DispatcherTimer _timer;

    /// <summary>Starts guarding <paramref name="windows"/>.</summary>
    public TopmostGuard(TimeSpan interval, params Window[] windows)
    {
        _windows = windows;
        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = interval };
        _timer.Tick += (_, _) => Check();
        _timer.Start();
    }

    /// <inheritdoc />
    public void Dispose() => _timer.Stop();

    private void Check()
    {
        foreach (var window in _windows)
        {
            var hwnd = NativeWindow.HandleOf(window);
            // A window the user took out of the topmost band ("Always on top" off) is left alone.
            if (hwnd != 0 && window.IsVisible && window.Topmost && NativeWindow.IsBelowNonTopmostWindow(hwnd))
            {
                NativeWindow.ReassertTopmost(hwnd);
            }
        }
    }
}
