using System.Windows;
using Pet.App.Interop;
using Pet.Common.Geometry;
using Pet.Common.Settings;

namespace Pet.App.Shell;

/// <summary>
/// Owns where the pet window sits: restores the saved spot (or bottom-right of the primary work area)
/// and persists drop positions, always clamped into the monitor work area.
/// </summary>
internal sealed class PetPlacement(Window pet, SettingsStore settings)
{
    private const double MarginDips = 16;

    /// <summary>Moves the pet to its saved or default spot. Call once the HWND exists (SourceInitialized).</summary>
    public void Restore()
    {
        var saved = settings.Current.PetPosition;
        var monitor = saved is { } point ? NativeWindow.MonitorAt(point) : NativeWindow.PrimaryMonitor();
        var size = ScreenGeometry.ToPixels(pet.Width, pet.Height, monitor.Dpi);
        var margin = ScreenGeometry.ToPixels(MarginDips, monitor.Dpi);
        var location = saved ?? ScreenGeometry.BottomRight(size, monitor.WorkArea, margin);
        var clamped = ScreenGeometry.ClampInto(PixelRect.At(location, size), monitor.WorkArea);
        NativeWindow.MoveTo(NativeWindow.HandleOf(pet), clamped);
    }

    /// <summary>Clamps a dropped pet into its monitor's work area and remembers the spot.</summary>
    public void Commit()
    {
        var hwnd = NativeWindow.HandleOf(pet);
        var rect = NativeWindow.GetRect(hwnd);
        var clamped = ScreenGeometry.ClampInto(rect, NativeWindow.MonitorOf(hwnd).WorkArea);
        if (clamped != rect.Location)
        {
            NativeWindow.MoveTo(hwnd, clamped);
        }

        settings.Update(s => s with { PetPosition = clamped });
    }
}
