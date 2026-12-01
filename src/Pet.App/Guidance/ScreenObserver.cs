using System.Drawing.Imaging;
using Pet.Common.Geometry;
using Pet.Common.Perception;
using Pet.Common.Reasoning;
using Pet.Common.Settings;
using Pet.Engine;
using Pet.Perception.Capture;
using Pet.Perception.Pipeline;
using Pet.Perception.Uia;
using Pet.Privacy;

namespace Pet.App.Guidance;

/// <summary>
/// Adapts the perception pipeline (<see cref="ScreenReader"/>) to the engine's <see cref="IScreenObserver"/>: reads the
/// current scope under the engine's permit, applies the opt-in redaction (blurred edit boxes and personal data, after the
/// exclusion blackout), encodes the frame for the model at the configured size and disposes it at once, takes redacted
/// close-ups of part of the scope (no scan), and finds a single element again through the scanner. Perception errors
/// become <see cref="ScreenObservationException"/> so the engine never sees perception types.
/// </summary>
/// <param name="reader">The perception pipeline.</param>
/// <param name="scanner">The UI Automation scanner the pipeline uses (for single-element lookups).</param>
/// <param name="settings">
/// For the exclusion list, redaction toggles and image size (read on every observation, so edits apply at the next step).
/// </param>
/// <param name="scope">The current scope (the bubble's toggle).</param>
/// <param name="ownWindowRects">The pet's visible windows, blacked out belt-and-braces. Called on the UI thread.</param>
/// <param name="keepVisible">The target of the current "type" step (redaction leaves it readable), or null.</param>
internal sealed class ScreenObserver(
    ScreenReader reader,
    IUiTreeScanner scanner,
    SettingsStore settings,
    Func<Scope> scope,
    Func<IReadOnlyCollection<PixelRect>> ownWindowRects,
    Func<PixelRect?> keepVisible) : IScreenObserver
{
    /// <summary>Wider than any desktop: a training shot asks for everything, and the reader clips it to the scope.</summary>
    private static readonly PixelRect Everywhere = PixelRect.FromEdges(-100_000, -100_000, 100_000, 100_000);

    private IReadOnlyList<PixelRect> _lastBlurred = [];

    /// <summary>
    /// A training screenshot (opt-in, written to disk, never sent): the scope as the user sees it, this app's windows
    /// left in (the pet, its ring and arrow, the bubble, unless "Hide the pet from screenshots" is on), excluded windows
    /// blacked out, and with redaction on, what the last observation blurred blurred again. PNG at full resolution; null
    /// when the scope is not visible.
    /// </summary>
    public async Task<(byte[] Png, PixelRect Area, bool Redacted)?> CaptureTrainingShotAsync(CapturePermit permit, CancellationToken cancellationToken)
    {
        var currentScope = scope();
        var exclusions = ExclusionList.From(settings.Current.Exclusions);
        var redaction = RedactionOptions.From(settings.Current);
        var blurred = _lastBlurred;
        try
        {
            using var frame = await reader.ReadAreaAsync(currentScope, Everywhere, exclusions, permit, showOwnWindows: true).ConfigureAwait(false);
            if (frame is null)
            {
                return null;
            }

            cancellationToken.ThrowIfCancellationRequested();
            var png = await Task.Run(
                () =>
                {
                    foreach (var rect in redaction.Any ? blurred : [])
                    {
                        if (rect.Intersect(frame.Rect) is { IsEmpty: false } inside)
                        {
                            frame.Blur(inside);
                        }
                    }

                    return frame.Encode(ImageFormat.Png);
                },
                cancellationToken).ConfigureAwait(false);
            permit.ThrowIfRevoked();
            return (png, frame.Rect, redaction.Any);
        }
        catch (Exception ex) when (Translate(ex) is { } translated)
        {
            throw translated;
        }
    }

    /// <inheritdoc />
    public async Task<ScreenObservation> ObserveAsync(CapturePermit permit, CancellationToken cancellationToken)
    {
        // Read UI state before the first await (the engine calls this on the UI thread).
        var currentScope = scope();
        var ownRects = ownWindowRects();
        var current = settings.Current;
        var exclusions = ExclusionList.From(current.Exclusions);
        var redaction = RedactionOptions.From(current, keepVisible());
        try
        {
            using var observation = await reader.ReadAsync(currentScope, exclusions, permit, ownRects).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();

            // Opt-in redaction after the blackout, then the model image and the edge-density map for placement, all from the
            // same frame on one thread (GDI+ bitmaps must not be used concurrently).
            var (redacted, image, density) = await Task.Run(
                () =>
                {
                    var result = Redactor.Redact(observation.Frame, observation.Model, redaction);
                    var encoded = observation.Frame.EncodeForModel(current.ImageLongEdge) with { Redacted = result.Ran };
                    return (result, encoded, TextDensity.Measure(observation.Frame));
                },
                cancellationToken).ConfigureAwait(false);
            permit.ThrowIfRevoked();
            _lastBlurred = redacted.Blurred;
            return new ScreenObservation(redacted.Model, image, density);
        }
        catch (Exception ex) when (Translate(ex) is { } translated)
        {
            throw translated;
        }
    }

    /// <inheritdoc />
    public async Task<ModelImage?> CaptureAreaAsync(PixelRect area, double scale, CapturePermit permit, CancellationToken cancellationToken)
    {
        var currentScope = scope();
        var ownRects = ownWindowRects();
        var exclusions = ExclusionList.From(settings.Current.Exclusions);
        var redaction = RedactionOptions.From(settings.Current);
        var blurred = _lastBlurred;
        try
        {
            using var frame = await reader.ReadAreaAsync(currentScope, area, exclusions, permit, ownRects).ConfigureAwait(false);
            if (frame is null)
            {
                return null;
            }

            cancellationToken.ThrowIfCancellationRequested();
            var longEdge = (int)Math.Round(Math.Max(frame.Rect.Width, frame.Rect.Height) * Math.Clamp(scale, 0.05, 1.0));

            // A close-up has no scan of its own: it blurs what the last full observation blurred (same screen, moments later).
            var image = await Task.Run(
                () =>
                {
                    foreach (var rect in redaction.Any ? blurred : [])
                    {
                        if (rect.Intersect(frame.Rect) is { IsEmpty: false } inside)
                        {
                            frame.Blur(inside);
                        }
                    }

                    return frame.EncodeForModel(longEdge) with { Redacted = redaction.Any };
                },
                cancellationToken).ConfigureAwait(false);
            permit.ThrowIfRevoked();
            return image;
        }
        catch (Exception ex) when (Translate(ex) is { } translated)
        {
            throw translated;
        }
    }

    /// <inheritdoc />
    public async Task<ElementLocation?> TryLocateAsync(ElementRef element, nint window, CapturePermit permit, CancellationToken cancellationToken)
    {
        try
        {
            var location = await scanner.LocateAsync(element, window, permit).WaitAsync(cancellationToken).ConfigureAwait(false);
            return location is null ? null : new ElementLocation(location.Rect, location.Offscreen);
        }
        catch (TimeoutException ex)
        {
            throw new ScreenObservationException("Finding the control again took too long. An app may be hung.", ex);
        }
    }

    /// <inheritdoc />
    public async Task<ScrollTarget?> FindScrollTargetAsync(ElementRef element, CapturePermit permit, CancellationToken cancellationToken)
    {
        try
        {
            var found = await scanner.FindScrollTargetAsync(element, permit).WaitAsync(cancellationToken).ConfigureAwait(false);
            return found is null ? null : new ScrollTarget(found.Rect, found.IsScrollBar, found.Direction);
        }
        catch (TimeoutException ex)
        {
            throw new ScreenObservationException("Finding the scroll bar took too long. An app may be hung.", ex);
        }
    }

    /// <summary>Perception failures as the engine's exceptions (it never sees perception types); null for anything else.</summary>
    private static ScreenObservationException? Translate(Exception ex) => ex switch
    {
        // The secure desktop or a black capture: the engine waits for the next foreground change.
        Pet.Perception.Pipeline.ScreenUnavailableException unavailable => new Pet.Engine.ScreenUnavailableException(unavailable.Message, unavailable),
        ScopeUnavailableException scope => new ScreenObservationException($"{scope.Message} Switch the scope back to Screen and try again.", scope),
        TimeoutException => new ScreenObservationException("Reading the screen took too long. An app may be hung.", ex),
        InvalidOperationException => new ScreenObservationException($"I could not read the screen: {ex.Message}", ex),
        _ => null,
    };
}
