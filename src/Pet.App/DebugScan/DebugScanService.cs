using Pet.App.ViewModels;
using Pet.Common.Geometry;
using Pet.Common.Perception;
using Pet.Common.Settings;
using Pet.Perception.Pipeline;
using Pet.Privacy;

namespace Pet.App.DebugScan;

/// <summary>
/// The "/scan" command (M1): one user-triggered read of the screen under the current scope, through the capture
/// gate as a one-shot permit. The result goes to the debug overlay, the step card summary and, only when enabled,
/// the debug frames folder. The frame is disposed before this returns.
/// </summary>
internal sealed class DebugScanService(
    CaptureGate gate,
    ScreenReader reader,
    SettingsStore settings,
    DebugOverlay overlay,
    DebugFrameStore frames,
    Func<IReadOnlyCollection<PixelRect>> ownWindowRects) : IDebugScan
{
    /// <summary>Shown by the capture indicator while the scan holds the gate open.</summary>
    public const string Destination = "Local (debug scan)";

    /// <inheritdoc />
    public async Task<string> ScanAsync(Scope scope, TimeSpan delay)
    {
        overlay.Clear();
        if (delay > TimeSpan.Zero)
        {
            // Nothing is read while waiting; Pause / Stop / Hide cancel the wait.
            await Task.Delay(delay, gate.Revocation);
        }

        using var permit = gate.BeginOneShot(Destination);
        var exclusions = ExclusionList.From(settings.Current.Exclusions);
        using var raw = await reader.ReadAsync(scope, exclusions, permit, ownWindowRects());
        permit.ThrowIfRevoked();

        // The same opt-in redaction a session applies, so the overlay and saved frames show what a model would get.
        var redaction = RedactionOptions.From(settings.Current);
        var redacted = await Task.Run(() => Redactor.Redact(raw.Frame, raw.Model, redaction));
        var observation = raw with { Model = redacted.Model };
        var json = ScreenModelJson.Serialize(observation.Model);
        var summary = ObservationSummary.Describe(observation, System.Text.Encoding.UTF8.GetByteCount(json));
        if (redacted.Ran)
        {
            summary += $"{Environment.NewLine}Redaction blurred {redacted.Blurred.Count} area(s).";
        }

        overlay.Show(observation.Model, observation.Redacted);

        if (settings.Current.SaveDebugFrames)
        {
            var stem = await frames.SaveAsync(observation, ScreenModelJson.Serialize(observation.Model, indented: true));
            summary += $"{Environment.NewLine}Saved frame-{stem}.png and model-{stem}.json";
        }

        return summary;
    }
}
