using System.Text.Json.Serialization;
using Pet.Common.Geometry;

namespace Pet.Common.Perception;

/// <summary>
/// One UI Automation element worth telling the model about: an actionable control or a named landmark.
/// Flags that are almost always at their usual value (enabled, on-screen, unfocused) are left out of the JSON.
/// </summary>
public sealed record UiElementInfo
{
    /// <summary>Stable id (see <see cref="ElementRef"/>).</summary>
    [JsonPropertyName("id")]
    public ElementRef Id { get; init; }

    /// <summary>UIA control type without the <c>ControlType.</c> prefix (Button, ListItem, Edit, ...).</summary>
    [JsonPropertyName("type")]
    public string Type { get; init; } = string.Empty;

    /// <summary>Name, or the resolved label for unnamed controls (LabeledBy, preceding text, help text).</summary>
    [JsonPropertyName("name")]
    public string Name { get; init; } = string.Empty;

    /// <summary>Bounding rectangle in physical screen pixels.</summary>
    [JsonPropertyName("rect")]
    public PixelRect Rect { get; init; }

    /// <summary>Whether the control accepts input. Written to JSON only when false.</summary>
    [JsonIgnore]
    public bool Enabled { get; init; } = true;

    /// <summary>UIA reports the element as scrolled or clipped out of view.</summary>
    [JsonPropertyName("offscreen")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Offscreen { get; init; }

    /// <summary>The element has keyboard focus.</summary>
    [JsonPropertyName("focused")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Focused { get; init; }

    /// <summary>A password field (its value is never read).</summary>
    [JsonPropertyName("password")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool IsPassword { get; init; }

    /// <summary>Available interaction patterns: Invoke, Toggle, Select, Value, ExpandCollapse. Written only when non-empty.</summary>
    [JsonIgnore]
    public IReadOnlyList<string> Patterns { get; init; } = [];

    /// <summary>UIA AutomationId, when the app sets one.</summary>
    [JsonPropertyName("aid")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? AutomationId { get; init; }

    /// <summary>UIA HelpText (tooltip-like description), when present.</summary>
    [JsonPropertyName("help")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? HelpText { get; init; }

    [JsonInclude]
    [JsonPropertyName("enabled")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    private bool? EnabledJson
    {
        get => Enabled ? null : false;
        init => Enabled = value ?? true;
    }

    [JsonInclude]
    [JsonPropertyName("patterns")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    private IReadOnlyList<string>? PatternsJson
    {
        get => Patterns.Count == 0 ? null : Patterns;
        init => Patterns = value ?? [];
    }
}
