using System.Text.Json.Serialization;
using Pet.Common.Geometry;

namespace Pet.Common.Perception;

/// <summary>
/// Compact description of what is on screen inside a scope (plan section 4.2): monitor, scope, foreground window
/// and the visible top-level windows with their actionable elements. All rectangles are physical pixels.
/// </summary>
public sealed record ScreenModel
{
    /// <summary>The primary monitor.</summary>
    [JsonPropertyName("monitor")]
    public MonitorSummary Monitor { get; init; } = new(0, 0, 96);

    /// <summary>The scope this model was built for.</summary>
    [JsonPropertyName("scope")]
    public Scope Scope { get; init; } = Scope.WholeScreen;

    /// <summary>The scope resolved to a screen rectangle (the capture rectangle).</summary>
    [JsonPropertyName("area")]
    public PixelRect Area { get; init; }

    /// <summary>The window the user is working in, when known.</summary>
    [JsonPropertyName("foreground")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ForegroundInfo? Foreground { get; init; }

    /// <summary>Visible top-level windows in z-order (top first).</summary>
    [JsonPropertyName("windows")]
    public IReadOnlyList<WindowInfo> Windows { get; init; } = [];

    /// <summary>
    /// The taskbar is set to auto-hide and is out of view, so Start and the taskbar buttons are not on screen until the
    /// pointer reaches the screen edge (or the Windows key opens Start).
    /// </summary>
    [JsonPropertyName("taskbarHidden")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool TaskbarHidden { get; init; }

    /// <summary>
    /// Lines of text local OCR read from the (already redacted) frame of this observation, or null when OCR did not run
    /// (no OCR language installed, or no frame). Never sent to a model as such: the model reads the screenshot itself.
    /// </summary>
    [JsonPropertyName("ocr")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<TextLine>? Text { get; init; }

    /// <summary>When the scan started.</summary>
    [JsonPropertyName("capturedAt")]
    public DateTimeOffset CapturedAt { get; init; }

    /// <summary>How long the UI Automation scan took.</summary>
    [JsonPropertyName("scanMs")]
    [JsonConverter(typeof(MillisecondsJsonConverter))]
    public TimeSpan ScanElapsed { get; init; }

    /// <summary>Total number of elements across all windows.</summary>
    [JsonIgnore]
    public int ElementCount => Windows.Sum(w => w.Elements.Count);
}

/// <summary>Monitor size and DPI as the model sees it.</summary>
/// <param name="W">Width in physical pixels.</param>
/// <param name="H">Height in physical pixels.</param>
/// <param name="Dpi">Effective DPI (96 = 100 %).</param>
public sealed record MonitorSummary(
    [property: JsonPropertyName("w")] int W,
    [property: JsonPropertyName("h")] int H,
    [property: JsonPropertyName("dpi")] uint Dpi);

/// <summary>The foreground window in brief.</summary>
/// <param name="Hwnd">Its handle.</param>
/// <param name="Title">Its title.</param>
/// <param name="Process">Its process name.</param>
public sealed record ForegroundInfo(
    [property: JsonPropertyName("hwnd"), JsonConverter(typeof(HwndJsonConverter))] nint Hwnd,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("process")] string Process);
