namespace Pet.Perception.Capture;

/// <summary>
/// The one place that knows the capture backends and their order (plan section 4.1): DXGI Desktop Duplication first
/// (fast, and it reports dirty rectangles for change detection), GDI <c>BitBlt</c> as the floor (RDP, GPUs without
/// duplication, a lost duplication). Adding a backend touches this file and the new backend's file only.
/// </summary>
public static class ScreenCaptures
{
    /// <summary>The whole-screen capture for the app and the tools: DXGI, falling back to GDI automatically.</summary>
    public static FallbackScreenCapture CreateDefault() => new(
        new CaptureBackend("DXGI", DxgiScreenCapture.Create),
        new CaptureBackend("GDI", () => new GdiScreenCapture()));
}
