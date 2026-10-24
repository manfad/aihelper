using Pet.Common.Geometry;
using Pet.Common.Perception;
using Pet.Common.Settings;
using Pet.Engine;
using Pet.Perception.Pipeline;
using Pet.Perception.Uia;
using Pet.Privacy;

namespace Pet.App.Guidance;

/// <summary>
/// Adapts the perception pipeline (<see cref="ScreenReader"/>) to the engine's <see cref="IScreenObserver"/>: reads the
/// current scope under the engine's permit, encodes the redacted frame for the model and disposes it at once, and finds a
/// single element again through the scanner. Perception errors become <see cref="ScreenObservationException"/> so the
/// engine never sees perception types.
/// </summary>
/// <param name="reader">The perception pipeline.</param>
/// <param name="scanner">The UI Automation scanner the pipeline uses (for single-element lookups).</param>
/// <param name="settings">For the exclusion list (read on every observation, so edits apply at the next step).</param>
/// <param name="scope">The current scope (the bubble's toggle).</param>
/// <param name="ownWindowRects">The pet's visible windows, blacked out belt-and-braces. Called on the UI thread.</param>
internal sealed class ScreenObserver(
    ScreenReader reader,
    IUiTreeScanner scanner,
    SettingsStore settings,
    Func<Scope> scope,
    Func<IReadOnlyCollection<PixelRect>> ownWindowRects) : IScreenObserver
{
    /// <inheritdoc />
    public async Task<ScreenObservation> ObserveAsync(CapturePermit permit, CancellationToken cancellationToken)
    {
        // Read UI state before the first await (the engine calls this on the UI thread).
        var currentScope = scope();
        var ownRects = ownWindowRects();
        var exclusions = ExclusionList.From(settings.Current.Exclusions);
        try
        {
            using var observation = await reader.ReadAsync(currentScope, exclusions, permit, ownRects).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            var image = await Task.Run(observation.Frame.EncodeForModel, cancellationToken).ConfigureAwait(false);
            permit.ThrowIfRevoked();
            return new ScreenObservation(observation.Model, image);
        }
        catch (Pet.Perception.Pipeline.ScreenUnavailableException ex)
        {
            // The secure desktop or a black capture: the engine waits for the next foreground change.
            throw new Pet.Engine.ScreenUnavailableException(ex.Message, ex);
        }
        catch (ScopeUnavailableException ex)
        {
            throw new ScreenObservationException($"{ex.Message} Switch the scope back to Screen and try again.", ex);
        }
        catch (TimeoutException ex)
        {
            throw new ScreenObservationException("Reading the screen took too long. An app may be hung.", ex);
        }
        catch (InvalidOperationException ex)
        {
            throw new ScreenObservationException($"I could not read the screen: {ex.Message}", ex);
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
}
