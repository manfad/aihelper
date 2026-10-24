using System.Windows.Input;
using System.Windows.Interop;
using Pet.App.ViewModels;
using Pet.Common.Settings;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Input.KeyboardAndMouse;

namespace Pet.App.Shell;

/// <summary>
/// System-wide hotkeys (plan section 3.2) through <c>RegisterHotKey</c> on a message-only window: each chord from
/// settings is registered for its action, and <c>WM_HOTKEY</c> runs it on the UI thread. Re-registered whenever the
/// settings change; a chord another app already holds, or one used twice, is reported as a conflict instead.
/// Use on the UI thread.
/// </summary>
internal sealed class GlobalHotkeys : IHotkeyStatus, IDisposable
{
    private const int FirstId = 0x5100;

    private readonly SettingsStore _settings;
    private readonly IReadOnlyList<(HotkeyAction Action, Action Run)> _bindings;
    private readonly HwndSource _window;
    private readonly Dictionary<int, Action> _registered = [];
    private readonly Dictionary<HotkeyAction, string> _status = [];
    private bool _suspended;

    /// <summary>Creates the message-only window and registers the chords from settings.</summary>
    /// <param name="settings">Where the chords live (watched for changes).</param>
    /// <param name="bindings">Each action and what it runs.</param>
    public GlobalHotkeys(SettingsStore settings, IReadOnlyList<(HotkeyAction Action, Action Run)> bindings)
    {
        _settings = settings;
        _bindings = bindings;

        // HWND_MESSAGE (-3) as parent: a window that only receives messages, never shown.
        _window = new HwndSource(new HwndSourceParameters("aihelper hotkeys") { ParentWindow = new IntPtr(-3), WindowStyle = 0 });
        _window.AddHook(OnMessage);
        settings.Changed += OnSettingsChanged;
        Register();
    }

    /// <inheritdoc />
    public event EventHandler? Changed;

    /// <inheritdoc />
    public IReadOnlyList<HotkeyAction> Actions => [.. _bindings.Select(b => b.Action)];

    /// <inheritdoc />
    public bool Suspended
    {
        get => _suspended;
        set
        {
            if (value == _suspended)
            {
                return;
            }

            _suspended = value;
            Register();
        }
    }

    /// <inheritdoc />
    public string Status(HotkeyAction action) => _status.GetValueOrDefault(action, "Not set");

    /// <inheritdoc />
    public void Dispose()
    {
        _settings.Changed -= OnSettingsChanged;
        UnregisterAll();
        _window.RemoveHook(OnMessage);
        _window.Dispose();
    }

    private void OnSettingsChanged(object? sender, SettingsChangedEventArgs e)
    {
        if (e.Previous.Hotkeys != e.Current.Hotkeys)
        {
            Register();
        }
    }

    /// <summary>Releases every chord, then registers the current ones (unless suspended) and records each status.</summary>
    private void Register()
    {
        UnregisterAll();
        _status.Clear();
        var hotkeys = _settings.Current.Hotkeys;
        var seen = new Dictionary<KeyChord, string>();
        var id = FirstId;
        foreach (var (action, run) in _bindings)
        {
            id++;
            var text = action.Get(hotkeys);
            if (string.IsNullOrWhiteSpace(text))
            {
                _status[action] = "Not set";
                continue;
            }

            if (!KeyChord.TryParse(text, out var chord) || !Enum.TryParse<Key>(chord.Key, ignoreCase: true, out var key) || key == Key.None)
            {
                _status[action] = $"\"{text}\" is not a valid shortcut (it needs Ctrl, Alt, Shift or Win plus a key)";
                continue;
            }

            if (seen.TryGetValue(chord, out var other))
            {
                _status[action] = $"Same shortcut as \"{other}\"; not registered";
                continue;
            }

            seen[chord] = action.Label;
            if (_suspended)
            {
                _status[action] = $"{chord} (paused while you record a shortcut)";
                continue;
            }

            var modifiers = (HOT_KEY_MODIFIERS)(uint)chord.Modifiers | HOT_KEY_MODIFIERS.MOD_NOREPEAT;
            if (PInvoke.RegisterHotKey((HWND)_window.Handle, id, modifiers, (uint)KeyInterop.VirtualKeyFromKey(key)))
            {
                _registered[id] = run;
                _status[action] = $"{chord}: registered";
            }
            else
            {
                _status[action] = $"{chord} is already used by another app; choose another";
            }
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void UnregisterAll()
    {
        foreach (var id in _registered.Keys)
        {
            PInvoke.UnregisterHotKey((HWND)_window.Handle, id);
        }

        _registered.Clear();
    }

    private IntPtr OnMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == (int)PInvoke.WM_HOTKEY && _registered.TryGetValue(wParam.ToInt32(), out var run))
        {
            handled = true;
            run();
        }

        return IntPtr.Zero;
    }
}
