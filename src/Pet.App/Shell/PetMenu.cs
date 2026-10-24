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
    /// <summary>Session and pet entries shared by every menu.</summary>
    public static IEnumerable<Control> SessionItems(ShellViewModel vm)
    {
        yield return Item("Pause", vm.PauseCommand);
        yield return Item("Resume", vm.ResumeCommand);
        yield return Item("Stop session", vm.StopCommand);
        yield return new Separator();
        yield return Item("Hide pet", vm.HidePetCommand);
        yield return ClickThroughItem(vm);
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

    private static MenuItem ClickThroughItem(ShellViewModel vm)
    {
        var item = Item("Click-through (hold Ctrl to grab)", vm.ToggleClickThroughCommand);
        item.SetBinding(MenuItem.IsCheckedProperty, new Binding(nameof(ShellViewModel.IsClickThrough)) { Source = vm, Mode = BindingMode.OneWay });
        return item;
    }
}
