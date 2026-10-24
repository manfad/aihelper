using System.Text.Json.Serialization;
using Pet.Common.Geometry;

namespace Pet.Common.Perception;

/// <summary>
/// One UI Automation element worth telling the model about: an actionable control or a named landmark.
/// Flags that are almost always at their usual value (enabled, on-screen, unfocused) are left out of the JSON.
/// </summary>
public sealed record UiElementInfo
{
    /// <summary>Longest edit-box value kept for checks.</summary>
    public const int MaxValueLength = 256;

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

    /// <summary>Toggle state for controls with the Toggle pattern: <c>on</c>, <c>off</c> or <c>indeterminate</c>; null otherwise.</summary>
    [JsonPropertyName("toggle")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ToggleState { get; init; }

    /// <summary>Selection state for controls with the SelectionItem pattern; null otherwise. Written to JSON only when true.</summary>
    [JsonIgnore]
    public bool? IsSelected { get; init; }

    /// <summary>
    /// The value of an edit box or combo box (at most <see cref="MaxValueLength"/> characters; never read for password
    /// fields). Used only by the local <c>value_equals</c> check: it is never serialized, so it never reaches a model,
    /// a debug file or a transcript.
    /// </summary>
    [JsonIgnore]
    public string? Value { get; init; }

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
    [JsonPropertyName("selected")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    private bool? SelectedJson
    {
        get => IsSelected == true ? true : null;
        init => IsSelected = value;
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
