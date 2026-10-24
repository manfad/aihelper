using Pet.Common.Perception;

namespace Pet.Engine;

/// <summary>
/// Perception gaps the engine learns about only through the screen model and the observer (plan sections 3.1 and 4.2):
/// <list type="bullet">
/// <item>The screen cannot be seen (<see cref="ScreenUnavailableException"/>: the secure desktop of a UAC prompt or the lock
/// screen, or an all-black capture): Confused with the observer's message, no capture, and the interrupted work picks up
/// by itself on the next foreground change (planning again, or pointing at the step again and checking it).</item>
/// <item>A window that runs as administrator has pixels but no element list (<see cref="WindowInfo.UiaUnavailableReason"/>
/// is <see cref="WindowInfo.ElevatedReason"/>): when a step is shown in such a window (or it is the foreground window),
/// <see cref="Notice"/> says so once per session.</item>
/// </list>
/// </summary>
public sealed partial class GuidanceEngine
{
    /// <summary>The once-per-session note about an elevated window.</summary>
    public const string ElevatedNotice = "That window runs as administrator, so I can only see its pixels; my pointing may be less exact.";

    private SessionState? _awaitingScreen;
    private bool _elevatedNoticed;

    /// <summary>A one-off note for the step card that changes nothing about the step (for example an elevated window).</summary>
    public event EventHandler<GuidanceMessageEventArgs>? Notice;

    /// <summary>The screen cannot be seen: explain, and remember what to pick up when it can be seen again.</summary>
    private void AwaitScreen(ScreenUnavailableException ex)
    {
        _awaitingScreen = State;
        _trace.Record("screen-unavailable", new { during = State.ToString(), message = ex.Message });
        EnterConfused(ex.Message);
    }

    /// <summary>True when a foreground change ends a "can't see the screen" pause (the interrupted work then resumes).</summary>
    private bool TryResumeScreen(ScreenWindowEventArgs e)
    {
        if (_awaitingScreen is not { } interrupted || State != SessionState.Confused)
        {
            return false;
        }

        _awaitingScreen = null;
        _trace.Record("screen-back", new { hwnd = HwndText(e.Hwnd), resume = interrupted.ToString() });
        if (interrupted == SessionState.Planning || _step is not { } step)
        {
            StartPlanning();
            return true;
        }

        // The step was being located or checked: point at it again, then check it (the user may have finished it meanwhile).
        var work = NewWork();
        _ = GuardAsync(
            async () =>
            {
                await ResumeStepAsync(step, null, work);
                if (State == SessionState.Waiting && interrupted == SessionState.Verifying)
                {
                    OnTrigger("the screen came back");
                }
            },
            work);
        return true;
    }

    /// <summary>Says once per session that the step's window (or the foreground window) runs as administrator.</summary>
    private void NoticeElevation(ScreenModel screen, nint targetWindow)
    {
        if (_elevatedNoticed)
        {
            return;
        }

        var elevated = screen.Windows.FirstOrDefault(w =>
            w.UiaUnavailableReason == WindowInfo.ElevatedReason && ((targetWindow != 0 && w.Hwnd == targetWindow) || w.IsForeground));
        if (elevated is null)
        {
            return;
        }

        _elevatedNoticed = true;
        _trace.Record("notice", new { kind = "elevated", window = elevated.Id, process = elevated.Process });
        Notice?.Invoke(this, new GuidanceMessageEventArgs(ElevatedNotice));
    }

    private void ResetResilience()
    {
        _awaitingScreen = null;
        _elevatedNoticed = false;
    }
}
