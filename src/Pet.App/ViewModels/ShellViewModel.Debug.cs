using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pet.App.Diagnostics;
using Pet.Common.Perception;
using Pet.Perception.Pipeline;

namespace Pet.App.ViewModels;

/// <summary>
/// Debug tools: the one-shot "/scan" command, the debug overlay toggle, debug frame storage and (M3) the session
/// transcripts folder, written while frame storage is on.
/// </summary>
public sealed partial class ShellViewModel
{
    private const int MaxScanDelaySeconds = 30;

    private readonly IDebugScan _debugScan;
    private readonly IDebugFrames _debugFrames;
    private readonly ISessionTranscripts _sessions;
    private readonly IAuditFile _audit;

    /// <summary>True from the moment a debug scan is requested (including its delay) until it finishes.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StateLabel))]
    [NotifyCanExecuteChangedFor(nameof(ScanNowCommand), nameof(PauseCommand), nameof(TogglePauseCommand), nameof(StopCommand))]
    private bool _isScanning;

    /// <summary>Persisted: whether the last scan result is drawn on screen.</summary>
    [ObservableProperty]
    private bool _isDebugOverlayOn = true;

    partial void OnIsScanningChanged(bool value) => SyncChatCard();

    partial void OnIsDebugOverlayOnChanged(bool value) => _settings.Update(s => s with { ShowDebugOverlay = value });

    /// <summary>Persisted: also write each scan's redacted frame and model to the frames folder. Off by default.</summary>
    [ObservableProperty]
    private bool _saveDebugFrames;

    partial void OnSaveDebugFramesChanged(bool value) => _settings.Update(s => s with { SaveDebugFrames = value });

    /// <summary>Recognises <c>/scan</c> and <c>/scan N</c> (wait N seconds first, so a menu can be opened).</summary>
    private static bool TryParseScanCommand(string text, out TimeSpan delay)
    {
        delay = TimeSpan.Zero;
        var parts = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length is 0 or > 2 || !parts[0].Equals("/scan", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (parts.Length == 2)
        {
            if (!int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var seconds))
            {
                return false;
            }

            delay = TimeSpan.FromSeconds(Math.Min(seconds, MaxScanDelaySeconds));
        }

        return true;
    }

    private bool CanScan => !IsScanning;

    [RelayCommand(CanExecute = nameof(CanScan))]
    private Task ScanNowAsync() => RunScanAsync(TimeSpan.Zero);

    [RelayCommand]
    private void ToggleDebugOverlay() => IsDebugOverlayOn = !IsDebugOverlayOn;

    [RelayCommand]
    private void ToggleSaveDebugFrames() => SaveDebugFrames = !SaveDebugFrames;

    [RelayCommand]
    private void OpenFramesFolder() => _debugFrames.OpenFolder();

    [RelayCommand]
    private void OpenSessionsFolder() => _sessions.OpenFolder();

    [RelayCommand]
    private void OpenAuditLog() => _audit.Open();

    [RelayCommand]
    private void OpenAppLog() => AppLog.Open();

    /// <summary>
    /// Deletes every saved frame, then offers (one chip question each, separately confirmed) to delete the session
    /// transcripts and to clear the audit log.
    /// </summary>
    [RelayCommand]
    private void DeleteAllFrames()
    {
        var removed = _debugFrames.DeleteAll() + Training.TrainingShots.DeleteAll();
        LastAsk = "Delete all frames";
        ClearStep();
        Reply = (removed == 1 ? "Deleted 1 file." : $"Deleted {removed} files.") + " Delete the session transcripts too?";
        IsBubbleOpen = IsPetVisible;
        ShowChoices(("Delete sessions", () => OfferAuditClear(DeletedSessions(_sessions.DeleteAll()))), ("Keep them", () => OfferAuditClear(string.Empty)));
    }

    private static string DeletedSessions(int removed) => removed == 1 ? "Deleted 1 transcript. " : $"Deleted {removed} transcripts. ";

    private void OfferAuditClear(string before)
    {
        var lines = _audit.Count;
        if (lines == 0)
        {
            Reply = before + "The audit log is empty.";
            return;
        }

        Reply = before + $"Clear the audit log as well ({lines} line(s))? It holds no content, only what was sent when.";
        ShowChoices(
            ("Clear audit log", () => Reply = _audit.Clear() ? "Audit log cleared." : "The audit log is open elsewhere; close it and try again."),
            ("Keep it", () => Reply = "Kept the audit log."));
    }

    private async Task RunScanAsync(TimeSpan delay)
    {
        if (IsScanning)
        {
            return;
        }

        IsScanning = true;
        LastAsk = delay > TimeSpan.Zero ? $"/scan {delay.TotalSeconds:0}" : "/scan";
        Reply = delay > TimeSpan.Zero
            ? $"Scanning in {delay.TotalSeconds:0} s. Open the menu or window you want me to read."
            : "Reading the screen…";
        try
        {
            Reply = await _debugScan.ScanAsync(Scope, delay);
        }
        catch (OperationCanceledException)
        {
            Reply = "Scan cancelled. Nothing was kept.";
        }
        catch (TimeoutException)
        {
            Reply = "The scan took too long and was stopped. An app may be hung.";
        }
        catch (ScopeUnavailableException ex)
        {
            Scope = Scope.WholeScreen;
            Reply = $"{ex.Message} Scope reset to Screen.";
        }
        catch (ScreenUnavailableException ex)
        {
            Reply = ex.Message;
        }
        catch (InvalidOperationException ex)
        {
            Reply = $"Could not read the screen: {ex.Message}";
        }
        finally
        {
            IsScanning = false;
        }
    }
}
