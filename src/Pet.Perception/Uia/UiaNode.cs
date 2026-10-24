using System.Windows.Automation;
using Pet.Common.Geometry;
using Pet.Common.Perception;

namespace Pet.Perception.Uia;

/// <summary>
/// The cached properties of one UIA element, read once on the UIA thread. Toggle, selection and value states come from
/// the same cache request (no extra round trip) and are read only when the element supports the pattern.
/// </summary>
internal sealed record UiaNode(
    AutomationElement Element,
    string Type,
    string Name,
    string AutomationId,
    PixelRect Rect,
    bool Enabled,
    bool Offscreen,
    bool Focused,
    bool IsPassword,
    string HelpText,
    IReadOnlyList<string> Patterns,
    string? ToggleState,
    bool? IsSelected,
    string? Value)
{
    private static readonly HashSet<string> ValueTypes = new(StringComparer.Ordinal) { "Edit", "ComboBox" };

    private static readonly (AutomationProperty Property, string Name)[] PatternProperties =
    [
        (AutomationElement.IsInvokePatternAvailableProperty, "Invoke"),
        (AutomationElement.IsTogglePatternAvailableProperty, "Toggle"),
        (AutomationElement.IsSelectionItemPatternAvailableProperty, "Select"),
        (AutomationElement.IsValuePatternAvailableProperty, "Value"),
        (AutomationElement.IsExpandCollapsePatternAvailableProperty, "ExpandCollapse"),
    ];

    /// <summary>
    /// The cache request used for every element (plan section 4.2): one cross-process round trip per element fetches
    /// all of these. <see cref="TreeScope.Element"/> only; children are reached through the ControlView walker.
    /// </summary>
    public static CacheRequest CreateCacheRequest()
    {
        var request = new CacheRequest { TreeScope = TreeScope.Element };
        foreach (var property in new[]
        {
            AutomationElement.NameProperty,
            AutomationElement.AutomationIdProperty,
            AutomationElement.ControlTypeProperty,
            AutomationElement.BoundingRectangleProperty,
            AutomationElement.IsEnabledProperty,
            AutomationElement.IsOffscreenProperty,
            AutomationElement.IsKeyboardFocusableProperty,
            AutomationElement.HasKeyboardFocusProperty,
            AutomationElement.LocalizedControlTypeProperty,
            AutomationElement.HelpTextProperty,
            AutomationElement.IsPasswordProperty,
            AutomationElement.LabeledByProperty,
            TogglePattern.ToggleStateProperty,
            SelectionItemPattern.IsSelectedProperty,
            ValuePattern.ValueProperty,
        })
        {
            request.Add(property);
        }

        foreach (var (property, _) in PatternProperties)
        {
            request.Add(property);
        }

        return request;
    }

    /// <summary>Reads the cached properties of <paramref name="element"/>; null when it vanished meanwhile.</summary>
    public static UiaNode? Read(AutomationElement element)
    {
        try
        {
            var cached = element.Cached;
            var type = cached.ControlType?.ProgrammaticName ?? string.Empty;
            if (type.StartsWith("ControlType.", StringComparison.Ordinal))
            {
                type = type["ControlType.".Length..];
            }

            var patterns = new List<string>(2);
            foreach (var (property, name) in PatternProperties)
            {
                if (element.GetCachedPropertyValue(property) is true)
                {
                    patterns.Add(name);
                }
            }

            var isPassword = cached.IsPassword;
            return new UiaNode(
                element,
                type,
                (cached.Name ?? string.Empty).Trim(),
                cached.AutomationId ?? string.Empty,
                ToPixels(cached.BoundingRectangle),
                cached.IsEnabled,
                cached.IsOffscreen,
                cached.HasKeyboardFocus,
                isPassword,
                (cached.HelpText ?? string.Empty).Trim(),
                patterns,
                patterns.Contains("Toggle") ? ReadToggle(element) : null,
                patterns.Contains("Select") && Cached(element, SelectionItemPattern.IsSelectedProperty) is bool selected ? selected : null,
                patterns.Contains("Value") && !isPassword && ValueTypes.Contains(type) ? ReadValue(element) : null);
        }
        catch (Exception ex) when (IsGone(ex))
        {
            return null;
        }
    }

    /// <summary>A cached property value, or null when the provider does not support it.</summary>
    private static object? Cached(AutomationElement element, AutomationProperty property)
    {
        var value = element.GetCachedPropertyValue(property, ignoreDefaultValue: true);
        return ReferenceEquals(value, AutomationElement.NotSupported) ? null : value;
    }

    private static string? ReadToggle(AutomationElement element) => Cached(element, TogglePattern.ToggleStateProperty) switch
    {
        System.Windows.Automation.ToggleState.On => "on",
        System.Windows.Automation.ToggleState.Off => "off",
        System.Windows.Automation.ToggleState.Indeterminate => "indeterminate",
        _ => null,
    };

    private static string? ReadValue(AutomationElement element) => Cached(element, ValuePattern.ValueProperty) is string value
        ? value.Length <= UiElementInfo.MaxValueLength ? value : value[..UiElementInfo.MaxValueLength]
        : null;

    /// <summary>The name of the element that labels this one (<c>LabeledBy</c>), or empty. One extra round trip.</summary>
    public string LabeledByName()
    {
        try
        {
            return (Element.Cached.LabeledBy?.Current.Name ?? string.Empty).Trim();
        }
        catch (Exception ex) when (IsGone(ex))
        {
            return string.Empty;
        }
    }

    /// <summary>The element's live rectangle and offscreen flag (one fresh round trip); null when it is gone.</summary>
    public static UiElementLocation? CurrentLocation(AutomationElement element)
    {
        try
        {
            var current = element.Current;
            return new UiElementLocation(ToPixels(current.BoundingRectangle), current.IsOffscreen);
        }
        catch (Exception ex) when (IsGone(ex))
        {
            return null;
        }
    }

    /// <summary>Exceptions that mean "this element (or its app) is not available", which the walk skips over.</summary>
    public static bool IsGone(Exception ex) =>
        ex is ElementNotAvailableException
            or System.Runtime.InteropServices.COMException
            or InvalidOperationException
            or UnauthorizedAccessException
            or TimeoutException;

    internal static PixelRect ToPixels(System.Windows.Rect rect)
    {
        if (rect.IsEmpty || double.IsInfinity(rect.Width) || double.IsInfinity(rect.Height) || double.IsNaN(rect.X))
        {
            return default;
        }

        return PixelRect.FromEdges(
            (int)Math.Round(rect.Left), (int)Math.Round(rect.Top), (int)Math.Round(rect.Right), (int)Math.Round(rect.Bottom));
    }
}
