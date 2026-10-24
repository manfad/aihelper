using Pet.Common.Perception;

namespace Pet.Engine;

/// <summary>Why a privacy sensor wants the session paused.</summary>
public enum PrivacyPauseReason
{
    /// <summary>A password field has keyboard focus.</summary>
    PasswordField,

    /// <summary>A window on the exclusion list came to the foreground.</summary>
    ExcludedWindow,
}

/// <summary>A privacy sensor wants the session paused.</summary>
/// <param name="reason">Why.</param>
public sealed class PrivacyPauseEventArgs(PrivacyPauseReason reason) : EventArgs
{
    /// <summary>Why.</summary>
    public PrivacyPauseReason Reason { get; } = reason;
}

/// <summary>
/// Local sensors for the auto-pause triggers of plan section 7 that the engine cannot see in a screen model: a password
/// field gaining focus (between observations) and a window on the exclusion list coming to the foreground. Implemented by
/// the shell (focus WinEvent + one UI Automation read; foreground WinEvent + the exclusion list). Events are raised on the
/// engine's context; nothing is raised outside <see cref="Start"/> … <see cref="Stop"/>.
/// </summary>
public interface IPrivacySensor
{
    /// <summary>Something private came to the front.</summary>
    event EventHandler<PrivacyPauseEventArgs>? PauseRequested;

    /// <summary>Starts watching (the engine calls it when a session starts running).</summary>
    void Start();

    /// <summary>Stops watching (Pause, Stop, Hide, Idle).</summary>
    void Stop();
}

/// <summary>
/// Auto-pause (plan section 7). The session pauses by itself, with a notice, when a password field has focus (seen by the
/// privacy sensor, or in an observation's screen model before anything is sent to the model) or when a window on the
/// exclusion list comes to the foreground. Resume is manual; a password field still focused then pauses again at the next
/// observation. The secure desktop is handled as before (<see cref="ScreenUnavailableException"/>).
/// </summary>
public sealed partial class GuidanceEngine
{
    /// <summary>The notice when a password field has focus.</summary>
    public const string PasswordPauseNotice = "Paused: a password field is in front. I don't look while you type it; press Resume when you're done.";

    /// <summary>The notice when an excluded app is in front.</summary>
    public const string ExcludedPauseNotice = "Paused: an excluded app is in front. Press Resume when you've switched away from it.";

    /// <summary>Raised after the session paused by itself (a password field, an excluded app); the message says why.</summary>
    public event EventHandler<GuidanceMessageEventArgs>? AutoPaused;

    private void SubscribeToPrivacy()
    {
        if (_services.Privacy is { } privacy)
        {
            privacy.PauseRequested += (_, e) => AutoPause(e.Reason);
        }
    }

    /// <summary>Stops before anything goes to the model when the observed screen has a focused password field.</summary>
    private static void ThrowIfPasswordFocused(ScreenModel screen)
    {
        if (screen.Windows.Any(w => w.Elements.Any(e => e.IsPassword && e.Focused)))
        {
            throw new PrivacyPauseException(PrivacyPauseReason.PasswordField);
        }
    }

    /// <summary>Pauses like the user's Pause (work cancelled, gate closed, sensors stopped), then says why.</summary>
    private void AutoPause(PrivacyPauseReason reason)
    {
        if (!State.IsRunning())
        {
            return;
        }

        _trace.Record("auto-pause", new { reason = reason.ToString() });
        _resumeTo = State == SessionState.Verifying ? SessionState.Waiting : State;
        CancelWork();
        TransitionTo(SessionState.Paused);
        AutoPaused?.Invoke(this, new GuidanceMessageEventArgs(reason == PrivacyPauseReason.PasswordField ? PasswordPauseNotice : ExcludedPauseNotice));
    }

    private void SyncPrivacy(bool running)
    {
        if (running == _privacyStarted || _services.Privacy is not { } privacy)
        {
            return;
        }

        if (running)
        {
            privacy.Start();
        }
        else
        {
            privacy.Stop();
        }

        _privacyStarted = running;
    }

    /// <summary>An observation showed something private; the guard turns it into an auto-pause.</summary>
    private sealed class PrivacyPauseException(PrivacyPauseReason reason) : Exception(reason.ToString())
    {
        public PrivacyPauseReason Reason { get; } = reason;
    }
}
