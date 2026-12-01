using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using Pet.App.ViewModels;

namespace Pet.App.Shell;

/// <summary>
/// Builds the shell's menu entries. Each call returns fresh controls (a MenuItem can only have one parent),
/// so the pet's right-click menu and the tray menu compose the same entries without sharing instances.
/// </summary>
internal static class PetMenu
{
    private static readonly BooleanToVisibilityConverter VisibleWhenTrue = new();

    /// <summary>Session and pet entries shared by every menu.</summary>
    public static IEnumerable<Control> SessionItems(ShellViewModel vm)
    {
        yield return Item("Pause", vm.PauseCommand);
        yield return Item("Resume", vm.ResumeCommand);
        yield return Item("Stop session", vm.StopCommand);
        yield return VisibleWhen(Item("Pause / play music", vm.Music.TogglePauseCommand), vm, nameof(ShellViewModel.IsMusicOn));
        yield return VisibleWhen(Item("Stop music", vm.Music.StopCommand), vm, nameof(ShellViewModel.IsMusicOn));
        yield return new Separator();
        foreach (var item in DebugItems(vm))
        {
            yield return item;
        }

        yield return new Separator();
        yield return Item("Hide pet", vm.HidePetCommand);
        yield return CheckItem("Click-through (hold Ctrl to grab)", vm.ToggleClickThroughCommand, vm, nameof(ShellViewModel.IsClickThrough));
        yield return Item("Settings", vm.OpenSettingsCommand);
        yield return new Separator();
        yield return Item("Quit", vm.QuitCommand);
    }

    /// <summary>A context menu holding <paramref name="items"/>, bound to <paramref name="vm"/>.</summary>
    public static ContextMenu Compose(ShellViewModel vm, IEnumerable<Control> items)
    {
        var menu = new ContextMenu { DataContext = vm };
        foreach (var item in items)
        {
            menu.Items.Add(item);
        }

        return menu;
    }

    /// <summary>A plain command entry.</summary>
    public static MenuItem Item(string header, ICommand command) => new() { Header = header, Command = command };

    /// <summary>
    /// Debug and privacy entries: one-shot scan, overlay toggle, frame storage, the frames and session folders (only while
    /// saving), deleting frames, and the audit and app logs.
    /// </summary>
    private static IEnumerable<Control> DebugItems(ShellViewModel vm)
    {
        yield return Item("Scan now (debug)", vm.ScanNowCommand);
        yield return CheckItem("Debug overlay", vm.ToggleDebugOverlayCommand, vm, nameof(ShellViewModel.IsDebugOverlayOn));
        yield return CheckItem("Save debug frames", vm.ToggleSaveDebugFramesCommand, vm, nameof(ShellViewModel.SaveDebugFrames));
        yield return VisibleWhen(Item("Open frames folder", vm.OpenFramesFolderCommand), vm, nameof(ShellViewModel.SaveDebugFrames));
        yield return VisibleWhen(Item("Open sessions folder", vm.OpenSessionsFolderCommand), vm, nameof(ShellViewModel.SaveDebugFrames));

        // Always offered: frames may remain from before saving was turned off, and the audit log is always written (and the app log, for window diagnostics).
        yield return Item("Delete all frames…", vm.DeleteAllFramesCommand);
        yield return Item("Open audit log", vm.OpenAuditLogCommand);
        yield return Item("Open app log", vm.OpenAppLogCommand);
    }

    private static MenuItem CheckItem(string header, ICommand command, ShellViewModel vm, string property)
    {
        var item = Item(header, command);
        item.SetBinding(MenuItem.IsCheckedProperty, new Binding(property) { Source = vm, Mode = BindingMode.OneWay });
        return item;
    }

    private static MenuItem VisibleWhen(MenuItem item, ShellViewModel vm, string property)
    {
        item.SetBinding(UIElement.VisibilityProperty, new Binding(property) { Source = vm, Converter = VisibleWhenTrue });
        return item;
    }
}
