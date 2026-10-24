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
        using var observation = await reader.ReadAsync(scope, exclusions, permit, ownWindowRects());
        permit.ThrowIfRevoked();

        var json = ScreenModelJson.Serialize(observation.Model);
        var summary = ObservationSummary.Describe(observation, System.Text.Encoding.UTF8.GetByteCount(json));
        overlay.Show(observation.Model, observation.Redacted);

        if (settings.Current.SaveDebugFrames)
        {
            var stem = await frames.SaveAsync(observation, ScreenModelJson.Serialize(observation.Model, indented: true));
            summary += $"{Environment.NewLine}Saved frame-{stem}.png and model-{stem}.json";
        }

        return summary;
    }
}
