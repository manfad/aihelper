using System.Text;
using Pet.Common.Reasoning;
using Pet.Common.Settings;

namespace Pet.Privacy;

/// <summary>
/// The current privacy policy state as plain text (the bubble's <c>/privacy</c> and <c>Pet.ScanCli --privacy</c> print the
/// same text): provider and whether frames leave the device, consent, storage, redaction, exclusions, auto-pause,
/// hotkeys and the audit log. Never prints a key, only where one comes from.
/// </summary>
public static class PrivacyReport
{
    /// <summary>The report for <paramref name="settings"/> and the provider <paramref name="model"/> built from them.</summary>
    /// <param name="settings">The settings.</param>
    /// <param name="model">The provider in use.</param>
    /// <param name="auditLines">Lines in the audit log.</param>
    public static string Describe(PetSettings settings, IVisionModel model, int auditLines)
    {
        var text = new StringBuilder();
        var destination = model.SendsDataOffDevice ? "Cloud: screenshots leave this computer" : "Local: nothing leaves this computer";
        text.AppendLine($"Provider: {model.Name} ({destination}){(string.IsNullOrWhiteSpace(model.Endpoint) ? string.Empty : $", endpoint {model.Endpoint}")}.");
        if (model.SetupProblem is { } problem && problem != ConsentPolicy.MissingConsent(model))
        {
            text.AppendLine($"Setup: {problem}");
        }

        text.AppendLine("Consent: " + (!ConsentPolicy.IsRequired(model)
            ? "not needed (frames stay on this computer)."
            : ConsentPolicy.HasConsent(settings, model) ? "given for this provider and endpoint." : "not given yet; asked before the first session."));
        text.AppendLine("When: only Planning and Verifying send a frame; Waiting watches locally; Paused, Stopped and Hidden read nothing.");
        var training = "\"Save training screenshots\" is on: each step the pet points at is saved, pet included, to "
            + "%LOCALAPPDATA%\\aihelper\\training (never uploaded).";
        text.AppendLine("Storage: " + ((settings.SaveDebugFrames, settings.SaveTrainingShots) switch
        {
            (true, var both) => "\"Save debug frames\" is on: frames, models and transcripts go to %LOCALAPPDATA%\\aihelper\\frames and \\sessions."
                + (both ? " " + training : string.Empty),
            (false, true) => training,
            _ => "nothing captured is written to disk.",
        }));
        var redaction = new List<string>();
        if (settings.RedactEditControls)
        {
            redaction.Add("edit boxes");
        }

        if (settings.RedactPiiText)
        {
            redaction.Add("e-mail, phone and card numbers");
        }

        text.AppendLine("Redaction: " + (redaction.Count == 0 ? "off (exclusions are still blacked out)." : $"blurs {string.Join(" and ", redaction)} before upload."));
        text.AppendLine($"Exclusions: {settings.Exclusions.ProcessNames.Count} process pattern(s), {settings.Exclusions.TitlePatterns.Count} title pattern(s); matching windows are blacked out and pause the session when in front.");
        text.AppendLine("Auto-pause: a focused password field, an excluded app in front; the secure desktop stops capture too.");
        text.AppendLine($"Hotkeys: show/hide {Chord(settings.Hotkeys.ShowHide)}, pause/resume {Chord(settings.Hotkeys.PauseResume)}, stop {Chord(settings.Hotkeys.Stop)}, scan {Chord(settings.Hotkeys.Scan)}.");
        text.Append($"Audit log: {auditLines} line(s) in %LOCALAPPDATA%\\aihelper\\audit.jsonl (one per upload, never content). API keys are stored encrypted for your Windows user and never shown.");
        return text.ToString();
    }

    private static string Chord(string text) => KeyChord.TryParse(text, out var chord) ? chord.ToString() : "not set";
}
