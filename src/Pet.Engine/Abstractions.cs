using Pet.Actions;
using Pet.Common.Actions;
using Pet.Common.Geometry;
using Pet.Common.Perception;
using Pet.Common.Reasoning;
using Pet.Common.Settings;
using Pet.Privacy;

namespace Pet.Engine;

/// <summary>One look at the screen as the engine needs it: the filtered model and the encoded screenshot.</summary>
/// <param name="Screen">The screen model after scope and exclusion filtering.</param>
/// <param name="Image">The redacted scope area, encoded for the model.</param>
/// <param name="Density">How busy each part of the frame looks (placement avoids covering text); null when unknown.</param>
public sealed record ScreenObservation(ScreenModel Screen, ModelImage Image, TextDensityMap? Density = null);

/// <summary>Reads the screen under a capture permit. Implemented by the shell over the perception pipeline.</summary>
public interface IScreenObserver
{
    /// <summary>Observes the current scope.</summary>
    /// <param name="permit">Capture permission; revoking it cancels the read.</param>
    /// <param name="cancellationToken">Cancelled when a newer command supersedes this one.</param>
    /// <exception cref="ScreenObservationException">The screen could not be read (scope gone, scan timed out).</exception>
    Task<ScreenObservation> ObserveAsync(CapturePermit permit, CancellationToken cancellationToken);

    /// <summary>
    /// Finds one element of the last observation again, cheaply: a single-element lookup by its stable id, no full scan,
    /// no capture, no model call (plan section 5.4, a moved window). Null when the element is gone.
    /// </summary>
    /// <param name="element">The element's stable id.</param>
    /// <param name="window">The top-level window it lives in.</param>
    /// <param name="permit">Capture permission (UI Automation reads go through the gate too).</param>
    /// <param name="cancellationToken">Cancelled when a newer move supersedes this one.</param>
    Task<ElementLocation?> TryLocateAsync(ElementRef element, nint window, CapturePermit permit, CancellationToken cancellationToken);

    /// <summary>
    /// A close-up of part of the current scope for the model (the two-image trick, plan section 6.2, and dialog crops,
    /// section 5.4): <paramref name="area"/> (clipped to the scope) captured now, redacted like a full observation, and
    /// encoded at <paramref name="scale"/> (at most 1, the screen's own resolution). No UI Automation scan. Null when the
    /// area is not visible in the scope.
    /// </summary>
    /// <param name="area">The screen area, physical pixels.</param>
    /// <param name="scale">Encoded pixels per screen pixel (0–1).</param>
    /// <param name="permit">Capture permission.</param>
    /// <param name="cancellationToken">Cancelled when newer work supersedes this.</param>
    /// <exception cref="ScreenObservationException">The screen could not be read.</exception>
    Task<ModelImage?> CaptureAreaAsync(PixelRect area, double scale, CapturePermit permit, CancellationToken cancellationToken);

    /// <summary>
    /// Where to scroll to bring an offscreen element back (plan section 5.4): the vertical scroll bar of its nearest
    /// scrollable container, or that container when it shows no scroll bar. Null when nothing scrollable is found (the
    /// engine then rings the window's edge). A single-element lookup: no scan, no capture.
    /// </summary>
    /// <param name="element">The offscreen element's stable id.</param>
    /// <param name="permit">Capture permission (UI Automation reads go through the gate).</param>
    /// <param name="cancellationToken">Cancelled when newer work supersedes this.</param>
    Task<ScrollTarget?> FindScrollTargetAsync(ElementRef element, CapturePermit permit, CancellationToken cancellationToken);
}

/// <summary>Where an element is now.</summary>
/// <param name="Rect">Its bounding rectangle, physical pixels.</param>
/// <param name="Offscreen">It is scrolled or clipped out of view.</param>
public sealed record ElementLocation(PixelRect Rect, bool Offscreen);

/// <summary>Where to scroll to bring an offscreen element back.</summary>
/// <param name="Rect">The vertical scroll bar, or the scrollable container when it shows none (physical pixels).</param>
/// <param name="IsScrollBar">True when <paramref name="Rect"/> is the scroll bar itself.</param>
/// <param name="Direction">+1 the element lies below the visible part, -1 above, 0 unknown.</param>
public sealed record ScrollTarget(PixelRect Rect, bool IsScrollBar, int Direction);

/// <summary>The screen could not be read; the message is phrased for the user.</summary>
public class ScreenObservationException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// The screen cannot be seen for now (plan section 3.1): the secure desktop (a UAC prompt, the lock screen) is up, or
/// capture returns only black. The engine explains and picks up again on the next foreground change.
/// </summary>
public sealed class ScreenUnavailableException(string message, Exception? inner = null) : ScreenObservationException(message, inner);

/// <summary>Moves the pet beside a target. Implemented by the shell (it owns the pet window).</summary>
public interface IPetMover
{
    /// <summary>Travels beside <paramref name="target"/> without covering it or <paramref name="avoid"/>; completes on arrival.</summary>
    /// <param name="target">The target rectangle in physical pixels.</param>
    /// <param name="avoid">"Likely next" controls not to cover.</param>
    /// <param name="clutter">How much text a spot would cover (0–1), from the observation; null when unknown.</param>
    /// <param name="cancellationToken">Stops the movement where it is.</param>
    Task MoveBesideAsync(PixelRect target, IReadOnlyList<PixelRect> avoid, Func<PixelRect, double>? clutter, CancellationToken cancellationToken);
}

/// <summary>
/// Receives a structured account of a session (the M3 session transcript): state transitions, triggers, check results,
/// model outcomes, timings and target rectangles. Never images, never keys. Implemented by the shell; calls arrive on the
/// engine's context and must return quickly.
/// </summary>
public interface ISessionTrace
{
    /// <summary>A new session for <paramref name="task"/> starts (a new transcript).</summary>
    void Begin(string task);

    /// <summary>One entry: what happened (<paramref name="kind"/>) and its details (a plain object serializable to JSON).</summary>
    void Record(string kind, object? data);
}

/// <summary>Discards the transcript.</summary>
public sealed class NoSessionTrace : ISessionTrace
{
    /// <summary>The shared instance.</summary>
    public static NoSessionTrace Instance { get; } = new();

    /// <inheritdoc />
    public void Begin(string task)
    {
    }

    /// <inheritdoc />
    public void Record(string kind, object? data)
    {
    }
}

/// <summary>
/// Records one line per decided action proposal (M7): allowed, edited, denied or blocked, with its exit code and size,
/// never its text or output. Implemented by the shell over the audit log; calls arrive on the engine's context.
/// </summary>
public interface IActionAudit
{
    /// <summary>Records what became of <paramref name="proposal"/>.</summary>
    /// <param name="proposal">The proposal as it was decided (the edited text for an edit).</param>
    /// <param name="plan">What its runner planned, or null when it never got that far.</param>
    /// <param name="outcome">What became of it.</param>
    /// <param name="elevated">Whether it asked for administrator rights.</param>
    void Record(ActionProposal proposal, ActionPlan? plan, ActionOutcome outcome, bool elevated);
}

/// <summary>
/// What the engine needs to offer and run actions (M7), for the settings in force: the settings themselves, the safety
/// policy over them, the one runner registry, and the audit. The engine asks for a fresh value whenever it decides
/// something, so a settings change applies to the next proposal.
/// </summary>
/// <param name="Settings">The actions settings.</param>
/// <param name="Policy">The safety policy over <paramref name="Settings"/>.</param>
/// <param name="Runners">The runners, one per kind.</param>
/// <param name="Audit">Where each decision is recorded.</param>
public sealed record ActionServices(ActionsSettings Settings, ActionPolicy Policy, ActionRunners Runners, IActionAudit Audit);

/// <summary>Everything the engine talks to, as abstractions.</summary>
/// <param name="Model">The vision model provider.</param>
/// <param name="Observer">Reads the screen.</param>
/// <param name="Resolver">Resolves targets against a screen model.</param>
/// <param name="Mover">Moves the pet.</param>
/// <param name="Gate">The capture gate the engine opens while it may capture.</param>
/// <param name="Events">Window events and local change detection between observations (none: Done only).</param>
/// <param name="Trace">The session transcript sink (none: discarded).</param>
/// <param name="Clock">Time source for debounces, bursts and the nudge (default: system time).</param>
/// <param name="Privacy">Auto-pause sensors: password focus and excluded foreground windows (none: screen models only).</param>
/// <param name="Actions">Actions for the current settings (M7); none: proposals are always dropped.</param>
public sealed record GuidanceServices(
    IVisionModel Model,
    IScreenObserver Observer,
    Targeting.ITargetResolver Resolver,
    IPetMover Mover,
    CaptureGate Gate,
    IScreenEvents? Events = null,
    ISessionTrace? Trace = null,
    TimeProvider? Clock = null,
    IPrivacySensor? Privacy = null,
    Func<ActionServices>? Actions = null);
