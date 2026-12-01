// How this solver could fail, written down before the code (plan section 3.4). Each case is handled where marked.
//
//  1. Target hugs a screen corner: two or three sides have no room. → The other sides and the diagonals are still
//     tried; when nothing fits, a Mini placement (shrunken pet, ring + arrow only).                          [Solve]
//  2. Target larger than the work area (a maximized window, the desktop): no side and no mini spot avoids it. → Mini at
//     the work-area corner that overlaps the target least, flagged CoversTarget so the caller knows.     [Fallback]
//  3. Target outside the work area (the taskbar's Start button lies below it): free space is measured against the work
//     area, so "above" wins; the pet never leaves the work area.                                [FreeSpace, Fits]
//  4. Pet already overlapping the target: the current position only feeds the travel score; it is never kept unless
//     it is itself a valid candidate.                                                                      [Score]
//  5. Zero-size or negative target (an empty UIA rect): inflated to at least 1 × 1 at its location so every side is
//     defined.                                                                                         [Normalize]
//  6. Pet bigger than the work area (tiny screen, huge scaling): nothing fits, even mini → corner fallback, clamped to
//     the work area's top-left.                                                                        [Fallback]
//  7. Avoid rectangles on every side (a dense toolbar or menu): each side also tries sliding past the blocking
//     rectangles; then diagonals; then mini; then mini ignoring the avoid list (still never on the target). [Solve]
//  8. Empty work area (monitor info failed): returns the current position unchanged, not Mini.             [Solve]
//  9. Nonsense gaps (negative, min > max): clamped to 0 ≤ min ≤ max.                                       [Solve]
// 10. Ties: candidates are generated in a fixed order (right, left, below, above, diagonals) and the first best wins,
//     so the result is deterministic and stable under tiny target jitter.                                  [Best]
// 11. The avoid list contains the target itself or duplicates: harmless, overlapping the target is rejected anyway.
// 12. The bubble cannot sit beside the pet without covering the target: the candidate stays valid but scores lower.
//
// 13. Dense text beside the target (a paragraph the user is reading): the injected Clutter scorer lowers candidates that
//     would cover it; without a scorer every spot counts as empty.                                         [Score]
// 14. The user prefers one side (settings): the injected SideBias raises that side's candidates; it only reorders valid
//     candidates, so a preferred side that does not fit is still rejected.                                  [Score]
// 15. A shell panel (Start, Search) is open: it is drawn above the pet, so a pet there is invisible. Hidden rectangles
//     are rejected in every pass, mini and last-resort included, and the fallback corner avoids them first. A target
//     inside one is stood beside from outside the panel: the panel itself becomes the rectangle to stand beside, and
//     the arrow from the hand still points in.                                                  [Solve, Fits, Fallback]

namespace Pet.Common.Geometry;

/// <summary>Where the pet sits relative to the target (the sprite picks its pointing pose from it).</summary>
public enum PlacementSide
{
    /// <summary>Right of the target (points left).</summary>
    Right,

    /// <summary>Left of the target (points right).</summary>
    Left,

    /// <summary>Below the target (points up).</summary>
    Below,

    /// <summary>Above the target (points down).</summary>
    Above,

    /// <summary>Below and right of the target.</summary>
    BelowRight,

    /// <summary>Below and left of the target.</summary>
    BelowLeft,

    /// <summary>Above and right of the target.</summary>
    AboveRight,

    /// <summary>Above and left of the target.</summary>
    AboveLeft,
}

/// <summary>Inputs of <see cref="PlacementSolver.Solve"/>, all in physical pixels.</summary>
/// <param name="Target">The control to stand beside.</param>
/// <param name="WorkArea">The monitor work area the pet must stay inside.</param>
/// <param name="Avoid">"Likely next" controls the pet must not cover.</param>
/// <param name="Pet">Full pet window size.</param>
/// <param name="MiniPet">Pet window size in mini mode.</param>
/// <param name="Bubble">Chat bubble size (scored, not required).</param>
/// <param name="Current">Current top-left of the pet (for travel distance).</param>
/// <param name="GapMin">Smallest gap between pet and target (plan: 12 px at 100 %).</param>
/// <param name="GapMax">Largest gap tried (plan: 24 px at 100 %).</param>
/// <param name="Clutter">
/// Optional scorer: how much text or detail (0–1) a candidate pet rectangle would cover (plan section 3.4, an edge-density
/// check on the screenshot). Injected so the solver stays pure; null scores every spot as empty.
/// </param>
/// <param name="SideBias">
/// Optional score added per side (the user's preferred side of a target). A preference only: it never makes a rejected
/// candidate valid. Null adds nothing.
/// </param>
/// <param name="Hidden">
/// Areas drawn above the pet (open Start or Search panels): a pet there could not be seen, so no candidate may touch
/// one (case 15). Null or empty: none.
/// </param>
public sealed record PlacementRequest(
    PixelRect Target,
    PixelRect WorkArea,
    IReadOnlyList<PixelRect> Avoid,
    PixelSize Pet,
    PixelSize MiniPet,
    PixelSize Bubble,
    PixelPoint Current,
    int GapMin,
    int GapMax,
    Func<PixelRect, double>? Clutter = null,
    Func<PlacementSide, double>? SideBias = null,
    IReadOnlyList<PixelRect>? Hidden = null);

/// <summary>The solver's answer.</summary>
/// <param name="Pet">Where the pet window goes (its size is the full or the mini size).</param>
/// <param name="Side">Which side of the target it is on.</param>
/// <param name="Mini">True when the pet must shrink (ring and arrow do the pointing).</param>
/// <param name="BubbleFits">True when the bubble fits beside the pet without covering the target.</param>
/// <param name="CoversTarget">True only in the last-resort fallback where no spot avoids the target.</param>
public sealed record Placement(PixelRect Pet, PlacementSide Side, bool Mini, bool BubbleFits, bool CoversTarget);

/// <summary>
/// Places the pet beside a target, never on it (plan section 3.4): candidates right / left / below / above at a
/// 12–24 px gap, then diagonals; candidates overlapping the target or an avoid rectangle, or leaving the work area, are
/// rejected; the rest are scored by free space on that side, travel distance, alignment and whether the bubble fits.
/// Pure: no WPF, no Win32.
/// </summary>
public static class PlacementSolver
{
    /// <summary>Multiplier on edge density: 1/3 or more counts as fully cluttered (text areas sit around 0.2–0.4).</summary>
    private const double ClutterGain = 3.0;

    /// <summary>Score lost by a fully cluttered spot (a fitting bubble is worth 8).</summary>
    private const double ClutterWeight = 12.0;

    private static readonly PlacementSide[] Order =
    [
        PlacementSide.Right, PlacementSide.Left, PlacementSide.Below, PlacementSide.Above,
        PlacementSide.BelowRight, PlacementSide.BelowLeft, PlacementSide.AboveRight, PlacementSide.AboveLeft,
    ];

    /// <summary>Chooses where the pet goes.</summary>
    public static Placement Solve(PlacementRequest request)
    {
        var area = request.WorkArea;
        if (area.IsEmpty)
        {
            // Case 8: nothing to reason about; stay put.
            return new Placement(PixelRect.At(request.Current, request.Pet), PlacementSide.Right, Mini: false, BubbleFits: false, CoversTarget: false);
        }

        var target = Normalize(request.Target);
        var gapMin = Math.Max(0, request.GapMin);
        var gapMax = Math.Max(gapMin, request.GapMax);
        IReadOnlyList<PixelRect> hidden = [.. (request.Hidden ?? []).Where(h => !h.IsEmpty)];

        // Case 15: a target inside an open panel is stood beside from outside it.
        foreach (var panel in hidden.Where(h => h.Intersects(target)))
        {
            target = Union(target, panel);
        }

        var r = request with { Target = target, GapMin = gapMin, GapMax = gapMax, Hidden = hidden };

        return Best(r, r.Pet, r.Avoid, mini: false)
            ?? Best(r, r.MiniPet, r.Avoid, mini: true)
            ?? Best(r, r.MiniPet, [], mini: true)
            ?? Fallback(r);
    }

    private static PixelRect Union(PixelRect a, PixelRect b) =>
        PixelRect.FromEdges(Math.Min(a.Left, b.Left), Math.Min(a.Top, b.Top), Math.Max(a.Right, b.Right), Math.Max(a.Bottom, b.Bottom));

    /// <summary>Case 5: an empty rectangle becomes at least 1 × 1 at its location.</summary>
    private static PixelRect Normalize(PixelRect target) =>
        new(target.Left, target.Top, Math.Max(1, target.Width), Math.Max(1, target.Height));

    private static Placement? Best(PlacementRequest r, PixelSize size, IReadOnlyList<PixelRect> avoid, bool mini)
    {
        // Hidden areas (case 15) block like avoid rectangles, but no pass ever drops them.
        avoid = [.. avoid, .. r.Hidden ?? []];
        Placement? best = null;
        var bestScore = double.NegativeInfinity;
        foreach (var gap in r.GapMin == r.GapMax ? new[] { r.GapMin } : new[] { r.GapMin, r.GapMax })
        {
            foreach (var side in Order)
            {
                foreach (var rect in Candidates(r.Target, r.WorkArea, size, side, gap, avoid))
                {
                    if (!Fits(rect, r.Target, r.WorkArea, avoid))
                    {
                        continue;
                    }

                    var bubbleFits = BubbleFits(rect, r);
                    var score = Score(rect, side, bubbleFits, r);
                    if (score > bestScore)
                    {
                        // Case 10: strictly greater, so the first of equal candidates wins.
                        bestScore = score;
                        best = new Placement(rect, side, mini, bubbleFits, CoversTarget: false);
                    }
                }
            }

            if (best is not null)
            {
                return best;
            }
        }

        return best;
    }

    /// <summary>Base positions for one side, plus variants slid past blocking avoid rectangles (case 7).</summary>
    private static IEnumerable<PixelRect> Candidates(PixelRect t, PixelRect area, PixelSize s, PlacementSide side, int gap, IReadOnlyList<PixelRect> avoid)
    {
        var centreX = t.Left + ((t.Width - s.Width) / 2);
        var centreY = t.Top + ((t.Height - s.Height) / 2);
        var horizontal = side is PlacementSide.Right or PlacementSide.Left;
        var vertical = side is PlacementSide.Below or PlacementSide.Above;
        var x = side switch
        {
            PlacementSide.Right or PlacementSide.BelowRight or PlacementSide.AboveRight => t.Right + gap,
            PlacementSide.Left or PlacementSide.BelowLeft or PlacementSide.AboveLeft => t.Left - gap - s.Width,
            _ => centreX,
        };
        var y = side switch
        {
            PlacementSide.Below or PlacementSide.BelowRight or PlacementSide.BelowLeft => t.Bottom + gap,
            PlacementSide.Above or PlacementSide.AboveRight or PlacementSide.AboveLeft => t.Top - gap - s.Height,
            _ => centreY,
        };

        var bases = new List<PixelRect> { new(x, y, s.Width, s.Height) };
        if (horizontal)
        {
            // Slide along the target's edge: aligned top, aligned bottom, and centred but kept inside the work area.
            bases.Add(new PixelRect(x, t.Top, s.Width, s.Height));
            bases.Add(new PixelRect(x, t.Bottom - s.Height, s.Width, s.Height));
            bases.Add(new PixelRect(x, Math.Clamp(centreY, area.Top, Math.Max(area.Top, area.Bottom - s.Height)), s.Width, s.Height));
        }
        else if (vertical)
        {
            bases.Add(new PixelRect(t.Left, y, s.Width, s.Height));
            bases.Add(new PixelRect(t.Right - s.Width, y, s.Width, s.Height));
            bases.Add(new PixelRect(Math.Clamp(centreX, area.Left, Math.Max(area.Left, area.Right - s.Width)), y, s.Width, s.Height));
        }

        foreach (var candidate in bases)
        {
            yield return candidate;
            if (!horizontal && !vertical)
            {
                continue;
            }

            foreach (var block in avoid.Where(a => a.Intersects(candidate)))
            {
                if (horizontal)
                {
                    yield return candidate with { Top = block.Top - s.Height };
                    yield return candidate with { Top = block.Bottom };
                }
                else
                {
                    yield return candidate with { Left = block.Left - s.Width };
                    yield return candidate with { Left = block.Right };
                }
            }
        }
    }

    /// <summary>Inside the work area (case 3), off the target, off every avoid rectangle.</summary>
    private static bool Fits(PixelRect rect, PixelRect target, PixelRect area, IReadOnlyList<PixelRect> avoid) =>
        area.Contains(rect) && !rect.Intersects(target) && !avoid.Any(a => a.Intersects(rect));

    private static bool BubbleFits(PixelRect pet, PlacementRequest r)
    {
        if (r.Bubble.Width <= 0 || r.Bubble.Height <= 0)
        {
            return true;
        }

        var at = ScreenGeometry.PlaceBeside(pet, r.Bubble, r.WorkArea, r.GapMin, keepClear: r.Target);
        var bubble = PixelRect.At(at, r.Bubble);
        return !bubble.Intersects(r.Target) && !bubble.Intersects(pet) && !(r.Hidden ?? []).Any(h => h.Intersects(bubble));
    }

    /// <summary>
    /// Room on that side, short travel (case 4), alignment, bubble readability, plain sides before diagonals, and not
    /// covering dense text (case 13).
    /// </summary>
    private static double Score(PixelRect rect, PlacementSide side, bool bubbleFits, PlacementRequest r)
    {
        var t = r.Target;
        var room = FreeSpace(side, t, r.WorkArea) / (double)Math.Max(1, side is PlacementSide.Right or PlacementSide.Left ? rect.Width : rect.Height);
        var travel = Math.Sqrt(Math.Pow(rect.Left - r.Current.X, 2) + Math.Pow(rect.Top - r.Current.Y, 2));
        var offset = side switch
        {
            PlacementSide.Right or PlacementSide.Left => Math.Abs((rect.Top + (rect.Height / 2)) - (t.Top + (t.Height / 2))),
            PlacementSide.Below or PlacementSide.Above => Math.Abs((rect.Left + (rect.Width / 2)) - (t.Left + (t.Width / 2))),
            _ => 0,
        };
        var diagonal = side >= PlacementSide.BelowRight;
        var clutter = r.Clutter is { } scorer ? Math.Clamp(scorer(rect) * ClutterGain, 0, 1) : 0;
        return (Math.Min(room, 3) * 10)
            - (clutter * ClutterWeight)
            - Math.Min(travel / 100, 20)
            - (offset / 50.0)
            + (bubbleFits ? 8 : 0)
            - (diagonal ? 4 : 0)
            - (Array.IndexOf(Order, side) * 0.25)
            + (r.SideBias?.Invoke(side) ?? 0);
    }

    private static int FreeSpace(PlacementSide side, PixelRect t, PixelRect area)
    {
        var right = area.Right - t.Right;
        var left = t.Left - area.Left;
        var below = area.Bottom - t.Bottom;
        var above = t.Top - area.Top;
        return Math.Max(0, side switch
        {
            PlacementSide.Right => right,
            PlacementSide.Left => left,
            PlacementSide.Below => below,
            PlacementSide.Above => above,
            PlacementSide.BelowRight => Math.Min(below, right),
            PlacementSide.BelowLeft => Math.Min(below, left),
            PlacementSide.AboveRight => Math.Min(above, right),
            _ => Math.Min(above, left),
        });
    }

    /// <summary>Cases 2 and 6: the work-area corner whose mini pet overlaps the target least.</summary>
    private static Placement Fallback(PlacementRequest r)
    {
        var a = r.WorkArea;
        var s = r.MiniPet;
        var corners = new (PixelPoint At, PlacementSide Side)[]
        {
            (new(a.Right - s.Width, a.Bottom - s.Height), PlacementSide.BelowRight),
            (new(a.Left, a.Bottom - s.Height), PlacementSide.BelowLeft),
            (new(a.Right - s.Width, a.Top), PlacementSide.AboveRight),
            (new(a.Left, a.Top), PlacementSide.AboveLeft),
        };

        var best = corners
            .Select(c => (c.Side, Rect: PixelRect.At(ScreenGeometry.ClampInto(PixelRect.At(c.At, s), a), s)))
            .OrderBy(c => (r.Hidden ?? []).Sum(h => Area(c.Rect.Intersect(h))))
            .ThenBy(c => Area(c.Rect.Intersect(r.Target)))
            .First();
        return new Placement(best.Rect, best.Side, Mini: true, BubbleFits: false, CoversTarget: best.Rect.Intersects(r.Target));
    }

    private static long Area(PixelRect rect) => rect.IsEmpty ? 0 : (long)rect.Width * rect.Height;
}
