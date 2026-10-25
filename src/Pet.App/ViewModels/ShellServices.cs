using Pet.App.Chat;
using Pet.App.Music;
using Pet.Common.Perception;

namespace Pet.App.ViewModels;

/// <summary>Runs one debug scan and describes the result. Implemented by the shell.</summary>
public interface IDebugScan
{
    /// <summary>Waits <paramref name="delay"/> (cancelled by Pause), then reads the screen once inside <paramref name="scope"/>.</summary>
    /// <returns>A short human-readable summary for the step card.</returns>
    Task<string> ScanAsync(Scope scope, TimeSpan delay);
}

/// <summary>The debug frames folder (only used when "Save debug frames" is on).</summary>
public interface IDebugFrames
{
    /// <summary>Opens the folder in Explorer, creating it if needed.</summary>
    void OpenFolder();

    /// <summary>Deletes every saved frame and model; returns how many files were removed.</summary>
    int DeleteAll();
}

/// <summary>The session transcripts folder (written only when "Save debug frames" is on).</summary>
public interface ISessionTranscripts
{
    /// <summary>Opens the folder in Explorer, creating it if needed.</summary>
    void OpenFolder();

    /// <summary>Deletes every saved transcript; returns how many files were removed.</summary>
    int DeleteAll();
}

/// <summary>One global hotkey as the settings window edits it: a label and where its chord lives in settings.</summary>
/// <param name="Label">What the hotkey does ("Pause / resume").</param>
/// <param name="Get">Reads its chord from the hotkey settings.</param>
/// <param name="Set">Writes its chord into the hotkey settings.</param>
public sealed record HotkeyAction(
    string Label,
    Func<Pet.Common.Settings.HotkeySettings, string> Get,
    Func<Pet.Common.Settings.HotkeySettings, string, Pet.Common.Settings.HotkeySettings> Set);

/// <summary>The global hotkeys and whether each one could be registered. Implemented by the shell.</summary>
public interface IHotkeyStatus
{
    /// <summary>The hotkeys, in the order the settings window lists them.</summary>
    IReadOnlyList<HotkeyAction> Actions { get; }

    /// <summary>
    /// True while every hotkey is released, so a chord can be recorded without triggering it (the settings window sets it
    /// while a recorder has focus).
    /// </summary>
    bool Suspended { get; set; }

    /// <summary>"Registered", "Not set", or why it could not be registered (in use by another app, a duplicate).</summary>
    string Status(HotkeyAction action);

    /// <summary>Raised after the registrations changed.</summary>
    event EventHandler? Changed;
}

/// <summary>The local audit log (one line per upload). Implemented by the shell.</summary>
public interface IAuditFile
{
    /// <summary>Lines in the log.</summary>
    int Count { get; }

    /// <summary>Opens the log in a text editor (an empty one when nothing was sent yet).</summary>
    void Open();

    /// <summary>Deletes the log; false when it could not be deleted.</summary>
    bool Clear();
}

/// <summary>Asks the user's consent for the provider in use (the first-run consent window). Implemented by the shell.</summary>
public interface IConsentPrompt
{
    /// <summary>True when the provider in use sends frames off the device and the user has not agreed yet.</summary>
    bool IsNeeded { get; }

    /// <summary>Shows the consent window and stores the answer.</summary>
    /// <returns>True when the user accepted.</returns>
    Task<bool> AskAsync();
}

/// <summary>What the shell hands the view model so it never needs to know about windows.</summary>
/// <param name="ScopePicker">Window and region pickers.</param>
/// <param name="DebugScan">The one-shot debug scan.</param>
/// <param name="DebugFrames">The debug frames folder.</param>
/// <param name="Sessions">The session transcripts folder.</param>
/// <param name="Consent">The consent window.</param>
/// <param name="Audit">The audit log.</param>
/// <param name="Music">The music player (<c>/play</c>).</param>
/// <param name="Chat">Text chat with the provider in use.</param>
public sealed record ShellServices(
    IScopePicker ScopePicker,
    IDebugScan DebugScan,
    IDebugFrames DebugFrames,
    ISessionTranscripts Sessions,
    IConsentPrompt Consent,
    IAuditFile Audit,
    MusicPlayer Music,
    ChatService Chat);
