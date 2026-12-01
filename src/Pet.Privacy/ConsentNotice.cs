using Pet.Common.Reasoning;
using Pet.Common.Settings;

namespace Pet.Privacy;

/// <summary>One titled paragraph of a notice.</summary>
/// <param name="Heading">Short heading ("Where it goes").</param>
/// <param name="Body">The paragraph.</param>
public sealed record NoticeSection(string Heading, string Body);

/// <summary>
/// The text of the first-run consent window (plan section 7): what is captured, when, where it goes, what is stored, and
/// how to pause or exclude windows. Built from the provider's own description (name, cloud or local, endpoint) and the
/// user's settings, so it always matches what will actually happen.
/// </summary>
public static class ConsentNotice
{
    private const string TrainingStored = " \"Save training screenshots\" is on: each step I point at is saved with me in it "
        + "to %LOCALAPPDATA%\\aihelper\\training. It never leaves this computer.";

    /// <summary>The window's title for <paramref name="model"/>.</summary>
    public static string Title(IVisionModel model) =>
        model.SendsDataOffDevice ? $"Before I send your screen to {model.Name}" : "Before I look at your screen";

    /// <summary>The notice's sections, in reading order.</summary>
    public static IReadOnlyList<NoticeSection> Describe(IVisionModel model, PetSettings settings)
    {
        var where = model.SendsDataOffDevice
            ? $"Screenshots go over the internet to {model.Name}"
                + (string.IsNullOrWhiteSpace(model.Endpoint) ? "'s API" : $" at {model.Endpoint.Trim()}")
                + ", a cloud service, to plan each step. They are used to answer and are not kept by this app."
            : $"Screenshots go to {model.Name} on this computer. Nothing leaves the device.";
        var pause = KeyChord.TryParse(settings.Hotkeys.PauseResume, out var chord) ? $"press {chord}, " : string.Empty;
        var exclusions = settings.Exclusions.ProcessNames.Count + settings.Exclusions.TitlePatterns.Count;
        var redaction = settings.RedactEditControls || settings.RedactPiiText
            ? "Redaction is on: edit boxes and/or e-mail, phone and card numbers are blurred before anything is sent."
            : "Optional redaction (Settings → Privacy) blurs edit boxes and e-mail, phone and card numbers before upload.";
        return
        [
            new("What is captured",
                "A screenshot of what you let me watch (the whole screen by default, or one window or region you pick), and a "
                + "list of the controls on it: their names, types and positions. Windows on your exclusion list are blacked "
                + "out and left out of the list; my own windows never appear. " + redaction),
            new("When",
                "Only during a guidance session, while I plan a step or check that you did it. While I wait for you to act, I "
                + "only watch locally (window events and a tiny 64×36 thumbnail compared on this computer) and nothing is sent. "
                + "Paused, stopped or hidden, I don't look at all. The pill at the top of the screen shows when I'm reading."),
            new("Where it goes", where),
            new("What is stored",
                (settings.SaveDebugFrames, settings.SaveTrainingShots) switch
                {
                    (true, var training) => "\"Save debug frames\" is on: frames, screen models and session transcripts are written to "
                        + "%LOCALAPPDATA%\\aihelper. Turn it off in Settings → Privacy to store nothing."
                        + (training ? TrainingStored : string.Empty),
                    (false, true) => TrainingStored.TrimStart(),
                    _ => "Nothing captured is stored on this computer. Each upload only adds one line (time, provider, sizes, never "
                        + "content) to the local audit log, %LOCALAPPDATA%\\aihelper\\audit.jsonl, so you can review what left.",
                }),
            new("You stay in control",
                $"To pause, {pause}click the pill, or use the pet's menu. Your exclusion list has {exclusions} "
                + "pattern(s); add apps or window titles in Settings → Privacy. Password fields and excluded apps pause me "
                + "by themselves. You can change the provider or review this notice in Settings at any time."),
        ];
    }
}
