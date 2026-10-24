using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Pet.App.ViewModels;
using Pet.Common.Settings;

namespace Pet.App.Views.Settings;

/// <summary>
/// Global hotkeys: one row per hotkey with a chord recorder, a Clear button and its registration status (registered, or
/// why not: in use by another app, a duplicate). Changes apply at once.
/// </summary>
public partial class HotkeysSection : UserControl, ISettingsSection
{
    private readonly SettingsContext _context;
    private readonly List<(HotkeyAction Action, TextBox Box, TextBlock Status)> _rows = [];

    /// <summary>Creates the section.</summary>
    public HotkeysSection(SettingsContext context)
    {
        _context = context;
        InitializeComponent();
        foreach (var action in context.Hotkeys.Actions)
        {
            AddRow(action);
        }

        // Only while shown: the hotkeys outlive the settings window.
        Loaded += (_, _) => context.Hotkeys.Changed += OnHotkeysChanged;
        Unloaded += (_, _) => context.Hotkeys.Changed -= OnHotkeysChanged;
    }

    /// <inheritdoc />
    public string Title => "Hotkeys";

    /// <inheritdoc />
    public string Applies => "Applies at once.";

    /// <inheritdoc />
    public Geometry Icon => SectionIcons.Hotkeys;

    /// <inheritdoc />
    public void Refresh()
    {
        var hotkeys = _context.Settings.Current.Hotkeys;
        foreach (var (action, box, _) in _rows)
        {
            box.Text = action.Get(hotkeys);
        }

        RefreshStatus();
    }

    private void RefreshStatus()
    {
        foreach (var (action, _, status) in _rows)
        {
            status.Text = _context.Hotkeys.Status(action);
        }
    }

    private void AddRow(HotkeyAction action)
    {
        var box = new TextBox { IsReadOnly = true, IsReadOnlyCaretVisible = false, Style = (Style)FindResource("SettingsField") };
        System.Windows.Automation.AutomationProperties.SetName(box, action.Label);
        var status = new TextBlock { Style = (Style)FindResource("SettingsNote") };
        var clear = new Button { Content = "Clear", Style = (Style)FindResource("ShellButton"), Margin = new Thickness(6, 0, 0, 4) };
        box.PreviewKeyDown += (_, e) => Record(action, box, e);
        box.GotKeyboardFocus += (_, _) => _context.Hotkeys.Suspended = true;
        box.LostKeyboardFocus += (_, _) => _context.Hotkeys.Suspended = false;
        clear.Click += (_, _) => Store(action, string.Empty);

        var line = new StackPanel { Orientation = Orientation.Horizontal };
        line.Children.Add(box);
        line.Children.Add(clear);
        Rows.Children.Add(new TextBlock { Text = action.Label, Style = (Style)FindResource("SettingsLabel") });
        Rows.Children.Add(line);
        Rows.Children.Add(status);
        _rows.Add((action, box, status));
    }

    /// <summary>Turns the pressed keys into a chord; modifiers alone wait for the key, Backspace / Delete clear.</summary>
    private void Record(HotkeyAction action, TextBox box, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key is Key.Tab)
        {
            return;
        }

        e.Handled = true;
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)
        {
            return;
        }

        var modifiers = ChordModifiers.None;
        var held = Keyboard.Modifiers;
        if (held.HasFlag(ModifierKeys.Control))
        {
            modifiers |= ChordModifiers.Ctrl;
        }

        if (held.HasFlag(ModifierKeys.Alt))
        {
            modifiers |= ChordModifiers.Alt;
        }

        if (held.HasFlag(ModifierKeys.Shift))
        {
            modifiers |= ChordModifiers.Shift;
        }

        if (held.HasFlag(ModifierKeys.Windows))
        {
            modifiers |= ChordModifiers.Win;
        }

        if (modifiers == ChordModifiers.None)
        {
            if (key is Key.Back or Key.Delete)
            {
                Store(action, string.Empty);
            }

            return;
        }

        var chord = new KeyChord(modifiers, key.ToString()).ToString();
        box.Text = chord;
        Store(action, chord);
    }

    private void Store(HotkeyAction action, string chord)
    {
        _context.Settings.Update(s => s with { Hotkeys = action.Set(s.Hotkeys, chord) });
        Refresh();
    }

    private void OnRestoreDefaults(object sender, RoutedEventArgs e)
    {
        _context.Settings.Update(s => s with { Hotkeys = new HotkeySettings() });
        Refresh();
    }

    private void OnHotkeysChanged(object? sender, EventArgs e) => RefreshStatus();
}
