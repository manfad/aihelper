using Pet.Common.Geometry;

namespace Pet.Perception.Uia;

/// <summary>
/// Tier 4 of the scan (plan section 4.2): which elements are worth keeping. Actionable controls always; custom
/// controls with an Invoke pattern; landmarks that help describe the screen (child windows, named panes and
/// groups, and in deep walks named text that is not just the content of an actionable parent).
/// </summary>
internal static class ElementRules
{
    private static readonly HashSet<string> Actionable = new(StringComparer.Ordinal)
    {
        "Button", "MenuItem", "ListItem", "TabItem", "Hyperlink", "CheckBox", "RadioButton",
        "ComboBox", "Edit", "Slider", "TreeItem", "SplitButton",
    };

    /// <summary>True for control types the user can act on.</summary>
    public static bool IsActionable(string type) => Actionable.Contains(type);

    /// <summary>Whether to keep <paramref name="node"/> in the model.</summary>
    /// <param name="node">The element.</param>
    /// <param name="area">Scope rectangle.</param>
    /// <param name="deep">The window is walked deeply.</param>
    /// <param name="insideActionable">The element's parent is itself an actionable element.</param>
    public static bool Keep(UiaNode node, PixelRect area, bool deep, bool insideActionable)
    {
        if (node.Offscreen || node.Rect.IsEmpty || !node.Rect.Intersects(area))
        {
            return false;
        }

        if (IsActionable(node.Type) || node.Patterns.Contains("Invoke"))
        {
            return true;
        }

        var named = node.Name.Length > 0;
        return node.Type switch
        {
            "Window" => true,
            "Pane" or "Group" => named,
            "Text" => deep && named && !insideActionable,
            _ => false,
        };
    }

    /// <summary>Whether to walk into <paramref name="node"/>'s children.</summary>
    public static bool Descend(UiaNode node, PixelRect area) =>
        node.Rect.IsEmpty ? !node.Offscreen : node.Rect.Intersects(area);
}
