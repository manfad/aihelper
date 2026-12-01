using Pet.Common.Geometry;
using Pet.Common.Perception;
using Pet.Common.Reasoning;

namespace Pet.Engine.Targeting;

/// <summary>
/// Pure resolution of a step target against a <see cref="ScreenModel"/> (plan section 5.2). Nothing from the model is
/// trusted: ids must exist in the current model, rectangles must be visible in the scope and at least 8 × 8 px, and a
/// confidence below 0.6 never points.
/// <list type="bullet">
/// <item><c>uia</c>: look the id up; missing once → <see cref="TargetResolution.NeedsRescan"/>; missing after the rescan →
/// fall back to the target's text, then its point, with confidence × 0.8.</item>
/// <item><c>text</c>: case-insensitive match on element names (exact, then starts-with, then contains), preferring the
/// foreground window, the named window, actionable control types and higher z-order. When no element matches, the
/// observation's OCR lines are searched (confidence × 0.8) and a hit snaps to the nearest actionable element within
/// 24 px.</item>
/// <item><c>point</c>: normalized → physical pixels inside the scope area, snapped to the nearest actionable element
/// within 24 px (scaled by DPI), otherwise a small box around the point.</item>
/// </list>
/// Distances (24 px snap, 200 px sibling radius) are 100 % values scaled by the monitor DPI.
/// </summary>
public sealed class TargetResolver : ITargetResolver
{
    /// <summary>Below this confidence the pet asks instead of pointing.</summary>
    public const double MinConfidence = 0.6;

    /// <summary>Confidence factor when a missing <c>uia</c> id falls back to text or point.</summary>
    public const double FallbackFactor = 0.8;

    private const int MinTargetPixels = 8;
    private const double SnapRadiusDips = 24;
    private const double SiblingRadiusDips = 200;
    private const double PointBoxDips = 32;
    private const int MaxCandidates = 4;
    private const int MaxSiblings = 12;

    private static readonly HashSet<string> ActionableTypes = new(StringComparer.Ordinal)
    {
        "Button", "SplitButton", "MenuItem", "ListItem", "DataItem", "TabItem", "Hyperlink", "CheckBox",
        "RadioButton", "ComboBox", "Edit", "Slider", "TreeItem",
    };

    /// <inheritdoc />
    public TargetResolution Resolve(TargetSpec? target, ScreenModel screen, bool afterRescan)
    {
        if (target is null || target.Kind == TargetKind.None)
        {
            return new TargetResolution.NoTarget();
        }

        var context = new Context(screen);
        switch (target.Kind)
        {
            case TargetKind.Uia:
                var id = target.ElementId ?? string.Empty;
                if (context.ById(id) is { } element)
                {
                    var found = new List<Ranked> { Rank(element) };
                    if (target.Confidence < MinConfidence && !string.IsNullOrWhiteSpace(target.Text))
                    {
                        // Unsure: offer same-named controls as alternatives in the chips.
                        found.AddRange(MatchText(context, target.Text, target.WindowId).Where(r => r.Rect != element.Element.Rect));
                    }

                    return Decide(context, found, target.Confidence, $"uia {id}");
                }

                if (!afterRescan)
                {
                    return new TargetResolution.NeedsRescan(id);
                }

                if (!string.IsNullOrWhiteSpace(target.Text))
                {
                    return ResolveText(context, target.Text, target.WindowId, target.Confidence * FallbackFactor, $"uia {id} missing → ");
                }

                if (target.Point is { } fallbackPoint)
                {
                    return Decide(context, MatchPoint(context, fallbackPoint), target.Confidence * FallbackFactor, $"uia {id} missing → point");
                }

                return new TargetResolution.Missing("The control I meant is not on screen any more.");

            case TargetKind.Text:
                return ResolveText(context, target.Text ?? string.Empty, target.WindowId, target.Confidence, string.Empty);

            case TargetKind.Point when target.Point is { } point:
                return Decide(context, MatchPoint(context, point), target.Confidence, "point");

            default:
                return new TargetResolution.Missing("The step did not say where to look.");
        }
    }

    /// <summary>
    /// A text target: element names first; when no element matches, the OCR lines of the observation (plan section 4.4 b)
    /// with confidence × <see cref="FallbackFactor"/>, snapped to the nearest actionable element within 24 px.
    /// </summary>
    private static TargetResolution ResolveText(Context context, string text, string? windowId, double confidence, string howPrefix)
    {
        var matches = MatchText(context, text, windowId);
        if (matches.Count > 0)
        {
            return Decide(context, matches, confidence, $"{howPrefix}text \"{text}\"");
        }

        var read = MatchOcr(context, text);
        return read.Count > 0
            ? Decide(context, read, confidence * FallbackFactor, $"{howPrefix}ocr \"{text}\"")
            : new TargetResolution.Missing(context.TaskbarHidden
                ? $"I couldn't find \"{text}\". Your taskbar is hidden: move the pointer to the bottom of the screen to show it, or press the Windows key to open Start."
                : $"I couldn't find \"{text}\" on the screen.");
    }

    /// <summary>Applies the confidence gate and the on-screen rules to ranked candidates.</summary>
    private static TargetResolution Decide(Context context, IReadOnlyList<Ranked> ranked, double confidence, string how)
    {
        var visible = ranked
            .Select(r => r with { Rect = r.Rect.Intersect(context.Area) })
            .Where(r => r.Rect.Width >= MinTargetPixels && r.Rect.Height >= MinTargetPixels)
            .ToList();
        if (visible.Count == 0)
        {
            return new TargetResolution.Missing(ranked.Count == 0
                ? "I'm not sure where that is on the screen."
                : "The control is too small or outside the area I'm watching. Try widening the scope to Screen.");
        }

        var candidates = Label(visible.Take(MaxCandidates).ToList());
        var best = visible[0];

        // Two equally good, separate matches (for example the same label in two windows): ask rather than guess.
        var tied = visible.Count > 1 && Math.Abs(visible[1].Score - best.Score) < 1e-9 && !visible[1].Rect.Intersects(best.Rect);
        if (confidence < MinConfidence || tied)
        {
            return new TargetResolution.Ambiguous(candidates, candidates.Count > 1 ? "Which one do you mean?" : $"Is it {candidates[0].Label}?");
        }

        return new TargetResolution.Found(best.Rect, Siblings(context, best), candidates[0], confidence, how);
    }

    private static List<Ranked> MatchText(Context context, string text, string? windowId)
    {
        var wanted = text.Trim();
        if (wanted.Length == 0)
        {
            return [];
        }

        var ranked = new List<Ranked>();
        foreach (var (window, element) in context.Elements)
        {
            var name = element.Name.Trim();
            if (name.Length == 0 || element.Offscreen)
            {
                continue;
            }

            double score;
            if (name.Equals(wanted, StringComparison.OrdinalIgnoreCase))
            {
                score = 3;
            }
            else if (name.StartsWith(wanted, StringComparison.OrdinalIgnoreCase))
            {
                score = 2;
            }
            else if (name.Contains(wanted, StringComparison.OrdinalIgnoreCase))
            {
                score = 1;
            }
            else if (name.Length >= 4 && wanted.Contains(name, StringComparison.OrdinalIgnoreCase))
            {
                // The model added words around the label ("Personalization settings").
                score = 0.75;
            }
            else
            {
                continue;
            }

            score += window.IsForeground ? 0.5 : 0;
            score += windowId is not null && window.Id == windowId ? 0.4 : 0;
            score += IsActionable(element) ? 0.3 : 0;
            score -= element.Enabled ? 0 : 0.5;
            score -= Math.Min(0.3, window.Z * 0.02);
            ranked.Add(new Ranked(window, element, element.Rect, score));
        }

        return [.. ranked.OrderByDescending(r => r.Score).DistinctBy(r => r.Rect)];
    }

    private static List<Ranked> MatchPoint(Context context, NormalizedPoint point)
    {
        var area = context.Area;
        var at = new PixelPoint(
            area.Left + (int)Math.Round(Math.Clamp(point.X, 0, 1) * area.Width),
            area.Top + (int)Math.Round(Math.Clamp(point.Y, 0, 1) * area.Height));
        var snapRadius = context.Px(SnapRadiusDips);

        var near = context.Elements
            .Where(p => IsActionable(p.Element) && !p.Element.Offscreen && !p.Element.Rect.IsEmpty)
            .Select(p => (p.Window, p.Element, Distance: Distance(p.Element.Rect, at)))
            .Where(p => p.Distance <= snapRadius * 3)
            .OrderBy(p => p.Distance)
            .ThenBy(p => (long)p.Element.Rect.Width * p.Element.Rect.Height)
            .ToList();

        var ranked = new List<Ranked>();
        if (near.Count == 0 || near[0].Distance > snapRadius)
        {
            // Nothing to snap to: a small box around the point is the target itself.
            var box = context.Px(PointBoxDips);
            ranked.Add(new Ranked(null, null, new PixelRect(at.X - (box / 2), at.Y - (box / 2), box, box), 1));
        }

        ranked.AddRange(near.Select(p => new Ranked(p.Window, p.Element, p.Element.Rect, 1 / (1 + p.Distance))));
        return ranked;
    }

    /// <summary>
    /// OCR lines that contain <paramref name="text"/> on whole words, best first (whole line, then line start, then
    /// inside). Each match snaps to the nearest actionable element within 24 px when there is one (the user clicks the
    /// control, not the label); otherwise the words themselves are the target.
    /// </summary>
    private static List<Ranked> MatchOcr(Context context, string text)
    {
        if (context.Text is not { Count: > 0 } lines || string.IsNullOrWhiteSpace(text))
        {
            return [];
        }

        var snapRadius = context.Px(SnapRadiusDips);
        var ranked = new List<Ranked>();
        foreach (var line in lines)
        {
            if (line.Find(text) is not { } hit || !hit.Rect.Intersects(context.Area))
            {
                continue;
            }

            var snap = context.Elements
                .Where(p => IsActionable(p.Element) && !p.Element.Offscreen && !p.Element.Rect.IsEmpty)
                .Select(p => (p.Window, p.Element, Distance: Distance(p.Element.Rect, hit.Rect)))
                .Where(p => p.Distance <= snapRadius)
                .OrderBy(p => p.Distance)
                .ThenBy(p => (long)p.Element.Rect.Width * p.Element.Rect.Height)
                .FirstOrDefault();
            ranked.Add(snap.Element is not null
                ? new Ranked(snap.Window, snap.Element, snap.Element.Rect, hit.Score, text.Trim())
                : new Ranked(null, null, AtLeast(hit.Rect, MinTargetPixels), hit.Score, text.Trim()));
        }

        return [.. ranked.OrderByDescending(r => r.Score).ThenBy(r => r.Rect.Top).DistinctBy(r => r.Rect)];
    }

    /// <summary>Grows <paramref name="r"/> around its centre to at least <paramref name="min"/> × <paramref name="min"/>.</summary>
    private static PixelRect AtLeast(PixelRect r, int min)
    {
        var width = Math.Max(min, r.Width);
        var height = Math.Max(min, r.Height);
        return new PixelRect(r.Left - ((width - r.Width) / 2), r.Top - ((height - r.Height) / 2), width, height);
    }

    /// <summary>Same window, same control type, centre within 200 px: what the user might click next.</summary>
    private static List<PixelRect> Siblings(Context context, Ranked best)
    {
        if (best.Window is not { } window || best.Element is not { } element)
        {
            return [];
        }

        var radius = context.Px(SiblingRadiusDips);
        var centre = Centre(best.Rect);
        return [.. window.Elements
            .Where(e => e.Type == element.Type && e.Rect != element.Rect && !e.Offscreen)
            .Select(e => e.Rect.Intersect(context.Area))
            .Where(r => !r.IsEmpty && Distance(r, centre) <= radius)
            .OrderBy(r => Distance(r, centre))
            .Take(MaxSiblings)];
    }

    private static TargetCandidate Candidate(Ranked r) =>
        new(r.Element?.Name is { Length: > 0 } name ? name : r.Read ?? r.Element?.Type ?? "this spot", r.Rect, r.Element?.Id.Value, r.Element?.Type, r.Window?.Id, r.Score);

    private static Ranked Rank((WindowInfo Window, UiElementInfo Element) pair) =>
        new(pair.Window, pair.Element, pair.Element.Rect, 1);

    /// <summary>Turns ranked matches into candidates whose labels are unique (chips must be distinguishable).</summary>
    private static List<TargetCandidate> Label(List<Ranked> ranked)
    {
        var candidates = ranked.Select(Candidate).ToList();
        var duplicates = candidates.GroupBy(c => c.Label, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var seen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        return [.. candidates.Select(c =>
        {
            if (!duplicates.Contains(c.Label))
            {
                return c;
            }

            var n = seen[c.Label] = seen.GetValueOrDefault(c.Label) + 1;
            var where = c.ControlType is { } type ? $"{type}, {Describe(c)}" : Describe(c);
            return c with { Label = $"{c.Label} ({where}{(n > 1 ? $" #{n}" : string.Empty)})" };
        })];

        static string Describe(TargetCandidate c) => c.WindowId is { } w ? $"window {w}" : "on screen";
    }

    private static bool IsActionable(UiElementInfo element) =>
        ActionableTypes.Contains(element.Type) || element.Patterns.Contains("Invoke");

    private static PixelPoint Centre(PixelRect r) => new(r.Left + (r.Width / 2), r.Top + (r.Height / 2));

    /// <summary>Distance from a point to a rectangle (0 inside).</summary>
    private static double Distance(PixelRect r, PixelPoint p)
    {
        var dx = Math.Max(Math.Max(r.Left - p.X, 0), p.X - (r.Right - 1));
        var dy = Math.Max(Math.Max(r.Top - p.Y, 0), p.Y - (r.Bottom - 1));
        return Math.Sqrt((dx * (double)dx) + (dy * (double)dy));
    }

    /// <summary>Gap between two rectangles (0 when they touch or overlap).</summary>
    private static double Distance(PixelRect a, PixelRect b)
    {
        var dx = Math.Max(0, Math.Max(a.Left - b.Right, b.Left - a.Right));
        var dy = Math.Max(0, Math.Max(a.Top - b.Bottom, b.Top - a.Bottom));
        return Math.Sqrt((dx * (double)dx) + (dy * (double)dy));
    }

    /// <summary>A candidate before labelling; <paramref name="Read"/> is the OCR line it came from, if any.</summary>
    private sealed record Ranked(WindowInfo? Window, UiElementInfo? Element, PixelRect Rect, double Score, string? Read = null);

    /// <summary>The model flattened once, with the scope area and DPI.</summary>
    private sealed class Context(ScreenModel screen)
    {
        public PixelRect Area { get; } = screen.Area.IsEmpty ? new PixelRect(0, 0, screen.Monitor.W, screen.Monitor.H) : screen.Area;

        public IReadOnlyList<(WindowInfo Window, UiElementInfo Element)> Elements { get; } =
            [.. screen.Windows.OrderBy(w => w.Z).SelectMany(w => w.Elements.Select(e => (w, e)))];

        /// <summary>The taskbar auto-hides and is out of view, so a target on it cannot be found.</summary>
        public bool TaskbarHidden { get; } = screen.TaskbarHidden;

        /// <summary>The OCR lines of the observation (null when OCR did not run).</summary>
        public IReadOnlyList<TextLine>? Text { get; } = screen.Text;

        public (WindowInfo Window, UiElementInfo Element)? ById(string id) =>
            id.Length == 0 ? null : Elements.FirstOrDefault(p => p.Element.Id.Value == id) is { Element: not null } hit ? hit : null;

        public int Px(double dips) => ScreenGeometry.ToPixels(dips, screen.Monitor.Dpi);
    }
}
