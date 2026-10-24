using System.Windows.Input;
using Pet.App.Interop;
using Pet.App.Overlay;
using Pet.App.Views;
using Pet.Common.Geometry;
using Pet.Perception.Desktop;

namespace Pet.App.Pickers;

/// <summary>
/// Adopts an interactive <see cref="OverlayWindow"/> as a window picker (plan section 1): the screen dims, the
/// top-level window under the cursor is highlighted with its title, a left click selects it, Esc or a right click
/// cancels. Hit-testing uses the same z-ordered enumeration as the scanner (this process excluded), because the
/// overlay itself is the window under the cursor.
/// </summary>
internal static class WindowPicker
{
    private const string Hint = "Click a window to watch it  ·  Esc or right-click to cancel";

    /// <summary>Shows the picker on <paramref name="overlay"/> (which it closes) and returns the chosen window.</summary>
    /// <param name="overlay">A fresh interactive overlay.</param>
    /// <param name="candidates">Pickable windows in z-order.</param>
    public static Task<TopLevelWindow?> PickAsync(OverlayWindow overlay, IReadOnlyList<TopLevelWindow> candidates)
    {
        var done = new TaskCompletionSource<TopLevelWindow?>();
        TopLevelWindow? hovered = null;

        TopLevelWindow? HitTest()
        {
            var cursor = NativeWindow.CursorPosition();
            return candidates.FirstOrDefault(w => w.Rect.Contains(cursor));
        }

        void Render()
        {
            var dpi = NativeWindow.PrimaryMonitor().Dpi;
            var shapes = new List<OverlayShape> { PickerVisuals.Mask(hovered?.Rect) };
            if (hovered is not null)
            {
                var inset = ScreenGeometry.ToPixels(8, dpi);
                var title = hovered.Title.Length > 0 ? hovered.Title : hovered.ClassName;
                shapes.Add(PickerVisuals.Outline(hovered.Rect));
                shapes.Add(PickerVisuals.Readout(
                    new PixelPoint(hovered.Rect.Left + inset, Math.Max(overlay.Bounds.Top, hovered.Rect.Top) + inset),
                    $"{title}  ({hovered.ProcessName})"));
            }

            shapes.Add(PickerVisuals.Hint(overlay.Bounds, dpi, Hint));
            overlay.Shapes = shapes;
        }

        void Finish(TopLevelWindow? result)
        {
            if (done.TrySetResult(result))
            {
                overlay.Close();
            }
        }

        overlay.MouseMove += (_, _) =>
        {
            var hit = HitTest();
            if (hit != hovered)
            {
                hovered = hit;
                Render();
            }
        };
        overlay.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            Finish(HitTest());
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
        };
        overlay.Closed += (_, _) => done.TrySetResult(null);

        overlay.Show();
        hovered = HitTest();
        Render();
        overlay.Activate();
        Keyboard.Focus(overlay);
        return done.Task;
    }
}
