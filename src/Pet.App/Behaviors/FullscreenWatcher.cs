using System.Windows;
using System.Windows.Threading;
using Pet.App.Interop;

namespace Pet.App.Behaviors;

/// <summary>
/// Polls whether another app is full screen on the monitor of <c>reference</c> and raises
/// <see cref="Changed"/> when that flips, so the shell can get out of the way of games, videos and slides.
/// </summary>
internal sealed class FullscreenWatcher : IDisposable
{
    private readonly Window _reference;
    private readonly DispatcherTimer _timer;

    /// <summary>Starts polling every <paramref name="interval"/>.</summary>
    public FullscreenWatcher(Window reference, TimeSpan interval)
    {
        _reference = reference;
        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = interval };
        _timer.Tick += (_, _) => Check();
        _timer.Start();
    }

    /// <summary>True while a full-screen app covers the reference window's monitor.</summary>
    public bool IsFullscreen { get; private set; }

    /// <summary>Raised when <see cref="IsFullscreen"/> changes.</summary>
    public event EventHandler? Changed;

    /// <inheritdoc />
    public void Dispose() => _timer.Stop();

    private void Check()
    {
        var hwnd = NativeWindow.HandleOf(_reference);
        var now = hwnd != 0 && NativeWindow.IsFullscreenAppOnMonitorOf(hwnd);
        if (now != IsFullscreen)
        {
            IsFullscreen = now;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }
}
