using System.Diagnostics;
using Pet.Common.Geometry;
using Pet.Common.Perception;
using Pet.Perception.Capture;
using Pet.Perception.Ocr;
using Pet.Privacy;

namespace Pet.Perception.Pipeline;

/// <summary>One gated look at the screen: the filtered model and the blacked-out frame. Dispose to free the frame.</summary>
/// <param name="Model">Screen model after scope and exclusion filtering.</param>
/// <param name="Frame">The captured scope area, already redacted.</param>
/// <param name="Redacted">Rectangles that were painted black.</param>
/// <param name="ExcludedWindows">Windows that matched the exclusion list.</param>
/// <param name="CaptureElapsed">Time spent copying pixels.</param>
public sealed record Observation(
    ScreenModel Model,
    Frame Frame,
    IReadOnlyList<PixelRect> Redacted,
    int ExcludedWindows,
    TimeSpan CaptureElapsed) : IDisposable
{
    /// <inheritdoc />
    public void Dispose() => Frame.Dispose();
}

/// <summary>
/// The perception pipeline in one call: build the model, filter it (scope, exclusions, own windows), capture the
/// scope area, black out what must not be seen, then read its text with local OCR (when an engine is given), all under
/// one <see cref="CapturePermit"/>. Nothing touches disk and nothing here leaves the device.
/// </summary>
public sealed class ScreenReader(ScreenModelBuilder builder, IScreenCapture capture, IOcrEngine? ocr = null)
{
    private readonly IOcrEngine _ocr = ocr ?? NoOcrEngine.Instance;

    /// <summary>Reads the screen inside <paramref name="scope"/>.</summary>
    /// <param name="scope">What to observe.</param>
    /// <param name="exclusions">The user's exclusion list.</param>
    /// <param name="permit">Capture permission; revoking it cancels the read and discards the frame.</param>
    /// <param name="ownWindowRects">This app's visible windows, blacked out belt-and-braces.</param>
    public async Task<Observation> ReadAsync(
        Scope scope,
        ExclusionList exclusions,
        CapturePermit permit,
        IReadOnlyCollection<PixelRect>? ownWindowRects = null)
    {
        var raw = await builder.BuildAsync(scope, exclusions, permit).ConfigureAwait(false);
        var filtered = ScopeFilter.Apply(raw, exclusions, Environment.ProcessId, ownWindowRects);

        permit.ThrowIfRevoked();
        var clock = Stopwatch.StartNew();
        var frame = await Task.Run(() => capture.Capture(filtered.Model.Area, permit), permit.Token).ConfigureAwait(false);
        var captureElapsed = clock.Elapsed;
        ScreenModel model;
        try
        {
            Redactor.BlackOut(frame, filtered.Blackout);
            permit.ThrowIfRevoked();

            // OCR reads the redacted frame only, on a worker thread; excluded windows are already black.
            var lines = await _ocr.ReadAsync(frame, permit).ConfigureAwait(false);
            permit.ThrowIfRevoked();
            model = ScreenModelBuilder.WithText(filtered.Model, lines);
        }
        catch
        {
            frame.Dispose();
            throw;
        }

        return new Observation(model, frame, filtered.Blackout, filtered.ExcludedWindows, captureElapsed);
    }
}
