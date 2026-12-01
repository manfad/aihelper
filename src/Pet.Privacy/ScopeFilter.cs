using Pet.Common.Geometry;
using Pet.Common.Perception;

namespace Pet.Privacy;

/// <summary>A screen model after <see cref="ScopeFilter.Apply"/>, plus what must be blacked out in its frame.</summary>
/// <param name="Model">The model with excluded, own and out-of-scope windows (and out-of-scope elements) removed.</param>
/// <param name="Blackout">Screen rectangles to paint black in the frame, already clipped to the scope area.</param>
/// <param name="ExcludedWindows">How many windows matched the exclusion list.</param>
public sealed record FilteredScreen(ScreenModel Model, IReadOnlyList<PixelRect> Blackout, int ExcludedWindows);

/// <summary>
/// Applies scope and exclusion rules to a raw screen model (plan sections 1 and 7). The exclusion list overrides the
/// scope; this app's own windows are always dropped and blacked out.
/// </summary>
public static class ScopeFilter
{
    /// <summary>Filters <paramref name="model"/>.</summary>
    /// <param name="model">The raw model from the scanner.</param>
    /// <param name="exclusions">The user's exclusion list.</param>
    /// <param name="ownProcessId">This app's process id; its windows never reach the model.</param>
    /// <param name="ownWindowRects">
    /// Rectangles of this app's visible windows (pet, bubble, indicator, settings, consent) to black out as well. The
    /// user may leave the pet visible to screenshots, so this, not the OS exclusion, is what keeps them out of a frame.
    /// Full-monitor overlays that only draw annotations are not passed (their rectangle is the whole screen).
    /// </param>
    /// <param name="keepOwnInFrame">
    /// True only for an opt-in training screenshot, which never leaves the computer: this app's windows are still dropped
    /// from the model but stay visible in the frame (<paramref name="ownWindowRects"/> is ignored). Exclusions still apply.
    /// </param>
    public static FilteredScreen Apply(
        ScreenModel model,
        ExclusionList exclusions,
        int ownProcessId,
        IEnumerable<PixelRect>? ownWindowRects = null,
        bool keepOwnInFrame = false)
    {
        var area = model.Area;
        var scoped = model.Scope is Scope.Window picked ? model.Windows.FirstOrDefault(w => w.Hwnd == picked.Hwnd) : null;
        var kept = new List<WindowInfo>();
        var blackout = new List<PixelRect>();
        var excluded = 0;

        foreach (var window in model.Windows)
        {
            if (window.ProcessId == ownProcessId)
            {
                if (!keepOwnInFrame)
                {
                    blackout.Add(window.Rect);
                }

                continue;
            }

            if (exclusions.Excludes(window.Process, window.Title))
            {
                excluded++;
                blackout.Add(window.Rect);
                continue;
            }

            if (!InScope(window, model.Scope, scoped, area))
            {
                // In window scope the crop of the picked window also shows whatever lies on top of it.
                if (scoped is not null && window.Z < scoped.Z && window.Rect.Intersects(scoped.Rect))
                {
                    blackout.Add(window.Rect);
                }

                continue;
            }

            var bounds = model.Scope is Scope.Window ? window.Rect : area;
            kept.Add(window with { Elements = [.. window.Elements.Where(e => e.Rect.Intersects(bounds))] });
        }

        if (!keepOwnInFrame)
        {
            blackout.AddRange(ownWindowRects ?? []);
        }
        var clipped = blackout.Select(r => r.Intersect(area)).Where(r => !r.IsEmpty).Distinct().ToList();
        // The foreground summary repeats a title; keep it only when its window survived the filter.
        var foreground = model.Foreground is { } fg && kept.Any(w => w.Hwnd == fg.Hwnd) ? fg : null;
        return new FilteredScreen(model with { Windows = kept, Foreground = foreground }, clipped, excluded);
    }

    private static bool InScope(WindowInfo window, Scope scope, WindowInfo? scoped, PixelRect area) => scope switch
    {
        // Windows the picked app opens on top of it (menus, dialogs) stay in scope; unrelated ones do not.
        Scope.Window => scoped is not null
            && (window.Hwnd == scoped.Hwnd || (window.ProcessId == scoped.ProcessId && window.Z < scoped.Z)),
        _ => window.Rect.Intersects(area),
    };
}
