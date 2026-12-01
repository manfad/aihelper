using System.Diagnostics;
using Pet.Common.Geometry;
using Pet.Common.Perception;
using Pet.Perception.Capture;
using Pet.Perception.Desktop;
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
        ThrowIfSecureDesktop();
        var raw = await builder.BuildAsync(scope, exclusions, permit).ConfigureAwait(false);
        var filtered = ScopeFilter.Apply(raw, exclusions, Environment.ProcessId, ownWindowRects);

        permit.ThrowIfRevoked();
        var clock = Stopwatch.StartNew();
        var frame = await Task.Run(() => CaptureVisible(filtered.Model.Area, permit), permit.Token).ConfigureAwait(false);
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

    /// <summary>
    /// Captures part of <paramref name="scope"/> for a close-up (the two-image trick, a dialog crop): no UI Automation scan,
    /// but the same exclusion, out-of-scope and own-window blackout as <see cref="ReadAsync"/>. Null when
    /// <paramref name="area"/> is not inside the scope.
    /// </summary>
    /// <param name="scope">What is being observed.</param>
    /// <param name="area">The screen area wanted (clipped to the scope).</param>
    /// <param name="exclusions">The user's exclusion list.</param>
    /// <param name="permit">Capture permission; revoking it cancels the read and discards the frame.</param>
    /// <param name="ownWindowRects">This app's visible windows, blacked out belt-and-braces.</param>
    /// <param name="showOwnWindows">
    /// Leave this app's windows visible (an opt-in training screenshot that stays on this computer); exclusions still
    /// apply. Never for a frame that goes to a model.
    /// </param>
    public async Task<Frame?> ReadAreaAsync(
        Scope scope,
        PixelRect area,
        ExclusionList exclusions,
        CapturePermit permit,
        IReadOnlyCollection<PixelRect>? ownWindowRects = null,
        bool showOwnWindows = false)
    {
        permit.ThrowIfRevoked();
        ThrowIfSecureDesktop();
        var filtered = ScopeFilter.Apply(ScreenModelBuilder.BuildWindows(scope), exclusions, Environment.ProcessId, ownWindowRects, showOwnWindows);
        var clipped = area.Intersect(filtered.Model.Area);
        if (clipped.IsEmpty)
        {
            return null;
        }

        // A close-up of dark content may well be black; the secure desktop was ruled out above.
        var frame = await Task.Run(() => CaptureVisible(clipped, permit, refuseBlack: false), permit.Token).ConfigureAwait(false);
        try
        {
            Redactor.BlackOut(frame, filtered.Blackout);
            permit.ThrowIfRevoked();
            return frame;
        }
        catch
        {
            frame.Dispose();
            throw;
        }
    }

    private static void ThrowIfSecureDesktop()
    {
        if (!InputDesktop.IsDefault())
        {
            throw new ScreenUnavailableException(ScreenUnavailableException.SecureDesktop);
        }
    }

    /// <summary>
    /// Captures <paramref name="area"/>, refusing what cannot be the real screen: the secure desktop (a failed copy while it
    /// is up) and an all-black frame (secure desktop, exclusive full-screen apps, protected video). Runs before redaction,
    /// so blacked-out exclusions never count as "black".
    /// </summary>
    private Frame CaptureVisible(PixelRect area, CapturePermit permit, bool refuseBlack = true)
    {
        Frame frame;
        try
        {
            frame = capture.Capture(area, permit);
        }
        catch (InvalidOperationException) when (!InputDesktop.IsDefault())
        {
            throw new ScreenUnavailableException(ScreenUnavailableException.SecureDesktop);
        }

        if (!refuseBlack || !frame.IsBlack())
        {
            return frame;
        }

        frame.Dispose();
        throw new ScreenUnavailableException(InputDesktop.IsDefault() ? ScreenUnavailableException.BlackScreen : ScreenUnavailableException.SecureDesktop);
    }
}

/// <summary>
/// The screen cannot be seen right now (plan section 3.1): the secure desktop (UAC prompt, lock screen) is up, or capture
/// returns only black. The message is phrased for the user; it passes once the user is back on the normal desktop.
/// </summary>
public sealed class ScreenUnavailableException(string message) : Exception(message)
{
    /// <summary>What the pet says while the secure desktop is up.</summary>
    public const string SecureDesktop = "I can't see the screen while that prompt is open. Finish it and I'll continue.";

    /// <summary>What the pet says when every captured pixel is black.</summary>
    public const string BlackScreen = "The screen looks black to me (a full-screen game or protected video?). Switch back and I'll continue.";
}
