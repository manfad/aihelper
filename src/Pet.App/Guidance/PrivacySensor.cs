using Pet.Engine;
using Pet.Perception.Desktop;
using Pet.Perception.Tracking;
using Pet.Perception.Uia;
using Pet.Privacy;

namespace Pet.App.Guidance;

/// <summary>
/// The engine's auto-pause sensors (plan section 7) over perception: the WinEvent tracker's foreground changes, checked
/// against the exclusion list, and focus changes (<see cref="FocusEvents"/>), checked with one UI Automation read of the
/// focused element under a capture permit (no permit, no read: the next observation's screen model covers it). Nothing is
/// raised outside <see cref="Start"/> … <see cref="Stop"/>. Use on the UI thread.
/// </summary>
internal sealed class PrivacySensor : IPrivacySensor
{
    private readonly FocusEvents _focus;
    private readonly UiaScanner _scanner;
    private readonly CaptureGate _gate;
    private bool _started;

    /// <summary>Wires the sensors; nothing runs until the engine calls <see cref="Start"/>.</summary>
    /// <param name="tracker">The WinEvent tracker (running while a session runs).</param>
    /// <param name="focus">Focus WinEvents (only this sensor starts them).</param>
    /// <param name="scanner">For the focused element's password flag.</param>
    /// <param name="gate">UI Automation reads need a permit.</param>
    /// <param name="exclusions">The current exclusion list.</param>
    public PrivacySensor(WindowTracker tracker, FocusEvents focus, UiaScanner scanner, CaptureGate gate, Func<ExclusionList> exclusions)
    {
        _focus = focus;
        _scanner = scanner;
        _gate = gate;
        tracker.ForegroundChanged += (_, e) =>
        {
            if (!_started)
            {
                return;
            }

            var (title, process) = TopLevelWindows.Describe(e.Hwnd);
            if (exclusions().Excludes(process, title))
            {
                PauseRequested?.Invoke(this, new PrivacyPauseEventArgs(PrivacyPauseReason.ExcludedWindow));
            }
        };
        focus.FocusChanged += async (_, _) => await CheckFocusAsync();
    }

    /// <inheritdoc />
    public event EventHandler<PrivacyPauseEventArgs>? PauseRequested;

    /// <inheritdoc />
    public void Start()
    {
        _started = true;
        _focus.Start();
    }

    /// <inheritdoc />
    public void Stop()
    {
        _started = false;
        _focus.Stop();
    }

    private async Task CheckFocusAsync()
    {
        if (!_started)
        {
            return;
        }

        using var permit = _gate.TryAcquire();
        if (permit is null)
        {
            return;
        }

        bool password;
        try
        {
            password = await _scanner.IsFocusedPasswordAsync(permit);
        }
        catch (Exception ex) when (ex is OperationCanceledException or TimeoutException)
        {
            return;
        }

        if (password && _started)
        {
            PauseRequested?.Invoke(this, new PrivacyPauseEventArgs(PrivacyPauseReason.PasswordField));
        }
    }
}
