using System.Globalization;
using System.Windows.Input;
using Pet.App.Interop;
using Pet.App.Overlay;
using Pet.App.Views;
using Pet.Common.Geometry;

namespace Pet.App.Pickers;

/// <summary>
/// Adopts an interactive <see cref="OverlayWindow"/> as a region picker (plan section 1): click-drag a rectangle
/// with a live size readout; releasing the mouse (or Enter) commits, Esc or a right click cancels. Selections smaller
/// than <see cref="MinimumSize"/> pixels on either side are not accepted.
/// </summary>
internal static class RegionPicker
{
    /// <summary>Smallest accepted width and height in physical pixels.</summary>
    public const int MinimumSize = 32;

    private const string Hint = "Drag to draw a region  ·  release or Enter to confirm  ·  Esc or right-click to cancel";
    private const string TooSmall = "That region is too small (at least 32 × 32 px). Drag again.";

    /// <summary>Shows the picker on <paramref name="overlay"/> (which it closes) and returns the drawn region.</summary>
    public static Task<PixelRect?> PickAsync(OverlayWindow overlay)
    {
        var done = new TaskCompletionSource<PixelRect?>();
        PixelPoint? start = null;
        PixelRect? selection = null;
        var hint = Hint;

        bool IsValid(PixelRect? rect) => rect is { Width: >= MinimumSize, Height: >= MinimumSize };

        PixelRect Current() =>
            PixelRect.FromCorners(start!.Value, NativeWindow.CursorPosition()).Intersect(overlay.Bounds);

        void Render()
        {
            var dpi = NativeWindow.PrimaryMonitor().Dpi;
            var shapes = new List<OverlayShape> { PickerVisuals.Mask(selection) };
            if (selection is { } rect)
            {
                var gap = ScreenGeometry.ToPixels(6, dpi);
                shapes.Add(PickerVisuals.Outline(rect));
                shapes.Add(PickerVisuals.Readout(
                    new PixelPoint(rect.Left, rect.Bottom + gap),
                    string.Create(CultureInfo.InvariantCulture, $"{rect.Width} × {rect.Height}")));
            }

            shapes.Add(PickerVisuals.Hint(overlay.Bounds, dpi, hint));
            overlay.Shapes = shapes;
        }

        void Finish(PixelRect? result)
        {
            if (done.TrySetResult(result))
            {
                overlay.Close();
            }
        }

        void Commit()
        {
            if (IsValid(selection))
            {
                Finish(selection);
                return;
            }

            selection = null;
            hint = TooSmall;
            Render();
        }

        overlay.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            start = NativeWindow.CursorPosition();
            selection = null;
            hint = Hint;
            overlay.CaptureMouse();
            Render();
        };
        overlay.MouseMove += (_, _) =>
        {
            if (start is null)
            {
                return;
            }

            selection = Current();
            Render();
        };
        overlay.MouseLeftButtonUp += (_, e) =>
        {
            if (start is null)
            {
                return;
            }

            e.Handled = true;
            selection = Current();
            start = null;
            overlay.ReleaseMouseCapture();
            Commit();
        };
        overlay.MouseRightButtonUp += (_, e) =>
        {
            e.Handled = true;
            Finish(null);
        };
        overlay.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                Finish(null);
            }
            else if (e.Key == Key.Enter && selection is not null)
            {
                e.Handled = true;
                start = null;
                overlay.ReleaseMouseCapture();
                Commit();
            }
        };
        overlay.Closed += (_, _) => done.TrySetResult(null);

        overlay.Show();
        Render();
        overlay.Activate();
        Keyboard.Focus(overlay);
        return done.Task;
    }
}
