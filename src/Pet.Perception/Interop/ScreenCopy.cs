using System.Drawing;
using Pet.Common.Geometry;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;

namespace Pet.Perception.Interop;

/// <summary>GDI copy of screen pixels: <c>BitBlt</c> from the desktop DC with <c>SRCCOPY | CAPTUREBLT</c>.</summary>
internal static class ScreenCopy
{
    /// <summary>
    /// Copies <paramref name="rect"/> (physical screen pixels) into a new 32-bpp bitmap. Layered windows are included
    /// (<c>CAPTUREBLT</c>); windows marked <c>WDA_EXCLUDEFROMCAPTURE</c> are not.
    /// </summary>
    /// <exception cref="InvalidOperationException">A GDI call failed (for example on the secure desktop).</exception>
    public static Bitmap Copy(PixelRect rect)
    {
        var screen = PInvoke.GetDC(HWND.Null);
        if (screen.IsNull)
        {
            throw new InvalidOperationException("GetDC(NULL) failed.");
        }

        var memory = PInvoke.CreateCompatibleDC(screen);
        var bitmap = PInvoke.CreateCompatibleBitmap(screen, rect.Width, rect.Height);
        try
        {
            if (memory.IsNull || bitmap.IsNull)
            {
                throw new InvalidOperationException("Could not create a GDI bitmap for the capture.");
            }

            var previous = PInvoke.SelectObject(memory, bitmap);
            var copied = PInvoke.BitBlt(
                memory, 0, 0, rect.Width, rect.Height, screen, rect.Left, rect.Top,
                ROP_CODE.SRCCOPY | ROP_CODE.CAPTUREBLT);
            PInvoke.SelectObject(memory, previous);
            if (!copied)
            {
                throw new InvalidOperationException("BitBlt from the desktop failed.");
            }

            return Image.FromHbitmap(bitmap);
        }
        finally
        {
            if (!bitmap.IsNull)
            {
                PInvoke.DeleteObject(bitmap);
            }

            if (!memory.IsNull)
            {
                PInvoke.DeleteDC(memory);
            }

            PInvoke.ReleaseDC(HWND.Null, screen);
        }
    }
}
