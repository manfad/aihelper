using Pet.Common.Geometry;
using Pet.Common.Perception;
using Pet.Common.Reasoning;

namespace Pet.Engine.Targeting;

/// <summary>An on-screen control that might be the target of a step.</summary>
/// <param name="Label">What it is called on screen (unique within one candidate list, for answer chips).</param>
/// <param name="Rect">Its visible rectangle in physical pixels.</param>
/// <param name="ElementId">Its element id, when it is a UI Automation element.</param>
/// <param name="ControlType">Its UIA control type, when known.</param>
/// <param name="WindowId">The screen-model id of its window, when known.</param>
/// <param name="Score">How well it matched (higher is better; only comparable within one list).</param>
public sealed record TargetCandidate(string Label, PixelRect Rect, string? ElementId, string? ControlType, string? WindowId, double Score);

/// <summary>What <see cref="ITargetResolver"/> made of a step's target.</summary>
public abstract record TargetResolution
{
    private TargetResolution()
    {
    }

    /// <summary>Point here.</summary>
    /// <param name="Rect">The target's visible rectangle (physical pixels, at least 8 × 8, inside the scope area).</param>
    /// <param name="LikelyNext">Sibling controls the placement solver should not cover.</param>
    /// <param name="Match">The candidate chosen.</param>
    /// <param name="Confidence">Confidence after the app's own adjustments.</param>
    /// <param name="How">Short description of how it was found (for debugging artifacts).</param>
    public sealed record Found(PixelRect Rect, IReadOnlyList<PixelRect> LikelyNext, TargetCandidate Match, double Confidence, string How)
        : TargetResolution;

    /// <summary>Not sure enough to point: ask the user to choose.</summary>
    /// <param name="Candidates">The best candidates, best first (never empty).</param>
    /// <param name="Question">The question to show.</param>
    public sealed record Ambiguous(IReadOnlyList<TargetCandidate> Candidates, string Question) : TargetResolution;

    /// <summary>Nothing suitable on screen.</summary>
    /// <param name="Reason">Why, phrased for the user.</param>
    public sealed record Missing(string Reason) : TargetResolution;

    /// <summary>A <c>uia</c> id is not in this model; observe once more and resolve again.</summary>
    /// <param name="ElementId">The id that was not found.</param>
    public sealed record NeedsRescan(string ElementId) : TargetResolution;

    /// <summary>The step has nothing to point at (kind none).</summary>
    public sealed record NoTarget : TargetResolution;
}

/// <summary>Turns a model's <see cref="TargetSpec"/> into a rectangle on the current screen (plan section 5.2).</summary>
public interface ITargetResolver
{
    /// <summary>Resolves <paramref name="target"/> against <paramref name="screen"/>.</summary>
    /// <param name="target">The step's target (null means nothing to point at).</param>
    /// <param name="screen">The current, filtered screen model.</param>
    /// <param name="afterRescan">True on the second try after <see cref="TargetResolution.NeedsRescan"/>.</param>
    TargetResolution Resolve(TargetSpec? target, ScreenModel screen, bool afterRescan);
}
