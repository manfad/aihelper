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
}

/// <summary>What the shell hands the view model so it never needs to know about windows.</summary>
/// <param name="ScopePicker">Window and region pickers.</param>
/// <param name="DebugScan">The one-shot debug scan.</param>
/// <param name="DebugFrames">The debug frames folder.</param>
/// <param name="Sessions">The session transcripts folder.</param>
public sealed record ShellServices(IScopePicker ScopePicker, IDebugScan DebugScan, IDebugFrames DebugFrames, ISessionTranscripts Sessions);
