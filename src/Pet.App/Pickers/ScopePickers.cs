using System.Windows.Threading;
using Pet.App.ViewModels;
using Pet.App.Views;
using Pet.Common.Perception;
using Pet.Perception.Desktop;

namespace Pet.App.Pickers;

/// <summary>
/// <see cref="IScopePicker"/> over the two picker adopters. Overlays come from the shell's factory, so the shell stays
/// the one place that creates windows. Each pick starts after pending input is processed, so the menu that launched
/// it has closed and cannot take focus back from the picker.
/// </summary>
internal sealed class ScopePickers(Func<OverlayWindow> createOverlay, Dispatcher dispatcher) : IScopePicker
{
    /// <inheritdoc />
    public async Task<Scope?> PickWindowAsync()
    {
        await dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        var monitor = TopLevelWindows.PrimaryMonitor();
        var candidates = TopLevelWindows.Enumerate(monitor.Bounds);
        var picked = await WindowPicker.PickAsync(createOverlay(), candidates);
        return picked is null ? null : new Scope.Window(picked.Hwnd, picked.Title.Length > 0 ? picked.Title : picked.ProcessName);
    }

    /// <inheritdoc />
    public async Task<Scope?> DrawRegionAsync()
    {
        await dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        var region = await RegionPicker.PickAsync(createOverlay());
        return region is { } rect ? new Scope.Region(rect) : null;
    }
}
