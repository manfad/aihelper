using System.Windows;
using System.Windows.Threading;
using Pet.App.Interop;

namespace Pet.App.Behaviors;

/// <summary>
/// Makes a window click-through (<c>WS_EX_TRANSPARENT</c>) while <see cref="Enabled"/>. Holding Ctrl
/// temporarily turns it solid again so the user can still drag it or right-click it; the key is polled
/// with <c>GetAsyncKeyState</c> because a click-through window never receives keyboard or mouse input.
/// </summary>
internal sealed class ClickThrough : IDisposable
{
    private readonly Window _window;
    private readonly DispatcherTimer _ctrlPoll;
    private bool _enabled;
    private bool _forced;
    private bool? _applied;

    /// <summary>Attaches to <paramref name="window"/>; starts disabled.</summary>
    public ClickThrough(Window window)
    {
        _window = window;
        _ctrlPoll = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(100) };
        _ctrlPoll.Tick += (_, _) => Apply();
        window.SourceInitialized += (_, _) => Apply();
    }

    /// <summary>Whether click-through is wanted. Polling runs only while enabled.</summary>
    public bool Enabled
    {
        get => _enabled;
        set
        {
            if (value == _enabled)
            {
                return;
            }

            _enabled = value;
            if (value)
            {
                _ctrlPoll.Start();
            }
            else
            {
                _ctrlPoll.Stop();
            }

            Apply();
        }
    }

    /// <summary>
    /// Click-through regardless of <see cref="Enabled"/> and Ctrl (the pet is click-through while it travels, so it never
    /// blocks a user who already knows the next click).
    /// </summary>
    public bool Forced
    {
        get => _forced;
        set
        {
            if (value != _forced)
            {
                _forced = value;
                Apply();
            }
        }
    }

    /// <inheritdoc />
    public void Dispose() => _ctrlPoll.Stop();

    private void Apply()
    {
        var hwnd = NativeWindow.HandleOf(_window);
        if (hwnd == 0)
        {
            return;
        }

        // Stay solid while Ctrl is held and for the rest of any drag that started with it.
        var transparent = _forced || (_enabled && !NativeWindow.IsControlKeyDown() && !_window.IsMouseCaptureWithin);
        if (transparent != _applied)
        {
            NativeWindow.SetClickThrough(hwnd, transparent);
            _applied = transparent;
        }
    }
}
