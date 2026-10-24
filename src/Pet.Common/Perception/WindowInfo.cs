using System.Text.Json.Serialization;
using Pet.Common.Geometry;

namespace Pet.Common.Perception;

/// <summary>A visible top-level window and the elements found in it.</summary>
public sealed record WindowInfo
{
    /// <summary>The <see cref="UiaUnavailableReason"/> of an elevated window: pixels only, no element list.</summary>
    public const string ElevatedReason = "elevated";

    /// <summary>Short id within one screen model (<c>w1</c>, <c>w2</c>, ... in z-order).</summary>
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    /// <summary>Window handle.</summary>
    [JsonPropertyName("hwnd")]
    [JsonConverter(typeof(HwndJsonConverter))]
    public nint Hwnd { get; init; }

    /// <summary>Window title (may be empty for menus and shell surfaces).</summary>
    [JsonPropertyName("title")]
    public string Title { get; init; } = string.Empty;

    /// <summary>Process name without extension (for example <c>explorer</c>).</summary>
    [JsonPropertyName("process")]
    public string Process { get; init; } = string.Empty;

    /// <summary>Owning process id.</summary>
    [JsonPropertyName("pid")]
    public int ProcessId { get; init; }

    /// <summary>Win32 window class (<c>#32768</c> is a context menu, <c>Shell_TrayWnd</c> the taskbar).</summary>
    [JsonPropertyName("class")]
    public string ClassName { get; init; } = string.Empty;

    /// <summary>Visible frame in physical pixels (DWM extended frame bounds, without invisible borders).</summary>
    [JsonPropertyName("rect")]
    public PixelRect Rect { get; init; }

    /// <summary>Z-order position; 0 is the top-most window in the model.</summary>
    [JsonPropertyName("z")]
    public int Z { get; init; }

    /// <summary>The window the user is working in.</summary>
    [JsonPropertyName("foreground")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool IsForeground { get; init; }

    /// <summary>The window was walked deeply (foreground or recently appeared) rather than shallowly.</summary>
    [JsonPropertyName("deep")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Deep { get; init; }

    /// <summary>The walk hit the per-window time budget (or the app was hung); <see cref="Elements"/> is partial.</summary>
    [JsonPropertyName("timedOut")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool TimedOut { get; init; }

    /// <summary>The walk hit the element cap; <see cref="Elements"/> is partial.</summary>
    [JsonPropertyName("truncated")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Truncated { get; init; }

    /// <summary>UI Automation could not read this window (typically an elevated app); only pixels are available.</summary>
    [JsonPropertyName("uiaUnavailable")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool UiaUnavailable { get; init; }

    /// <summary>
    /// Why <see cref="UiaUnavailable"/>, when known: <see cref="ElevatedReason"/> for a window that runs as administrator
    /// while this app does not (plan section 4.2). Null otherwise.
    /// </summary>
    [JsonPropertyName("uiaReason")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? UiaUnavailableReason { get; init; }

    /// <summary>Kept elements in tree order.</summary>
    [JsonPropertyName("elements")]
    public IReadOnlyList<UiElementInfo> Elements { get; init; } = [];
}
