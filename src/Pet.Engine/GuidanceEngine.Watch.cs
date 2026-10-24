using Pet.Common.Geometry;
using Pet.Common.Reasoning;

namespace Pet.Engine;

/// <summary>
/// What happens around a shown step while the user works (plan sections 5.3 item 4 and 5.4), without a model call:
/// <list type="bullet">
/// <item>The target's window moved or was resized: the target's rectangle is fetched again by its element id (one
/// lookup, no scan), placement runs again, and the pet and ring follow. Scrolled out of view: the instruction becomes
/// "Scroll down (or up) until you see …" and the ring goes to the scroll bar of the target's scrollable container (found
/// through UI Automation), or that container's right edge, or the window's; the next screen event looks again. Gone: a
/// short Confused note, one rescan, and a new plan if it is still not there.</item>
/// <item>The target's window was minimized: Confused, "Restore it and I'll continue", and the step comes back by itself
/// when the window does.</item>
/// <item>Twenty seconds in Waiting without any event: a nudge, and change detection pauses until the next window event
/// (no capture at all until something happens).</item>
/// </list>
/// </summary>
public sealed partial class GuidanceEngine
{
    /// <summary>Quiet time in Waiting before the nudge.</summary>
    public static readonly TimeSpan NudgeAfter = TimeSpan.FromSeconds(20);

    /// <summary>Quiet time after the target's window last moved before the target is looked up again.</summary>
    public static readonly TimeSpan MoveDebounce = TimeSpan.FromMilliseconds(150);

    /// <summary>The engine's own nudge when nothing happened for a while (the shell may say it in its own words).</summary>
    public const string NudgeText = "Still with me? Click the highlighted control, or tell me if something looks different.";
    private const string MinimizedText = "The window was minimized. Restore it and I'll continue.";
    private const string LostText = "I lost sight of that control. Let me look again.";

    private CancellationTokenSource? _relocate;
    private CancellationTokenSource? _nudge;
    private nint _awaitingRestore;
    private bool _scrollHint;
    private bool _nudged;

    private void OnWindowMoved(ScreenWindowMovedEventArgs e)
    {
        if (!State.IsRunning())
        {
            return;
        }

        if (_awaitingRestore != 0 && e.Hwnd == _awaitingRestore)
        {
            Restore();
            return;
        }

        if (State != SessionState.Waiting || _target is not { } target || target.Window != e.Hwnd)
        {
            return;
        }

        // A move just repositions; it is not the user doing the step.
        _trace.Record("event", new { kind = "target window moved", hwnd = HwndText(e.Hwnd), rect = e.Rect });
        RestartNudge();
        ScheduleRelocate(e.Rect);
    }

    private void OnWindowMinimized(ScreenWindowEventArgs e)
    {
        if (!State.IsRunning())
        {
            return;
        }

        if (State is SessionState.Waiting or SessionState.Verifying && _target is { } target && target.Window == e.Hwnd)
        {
            _trace.Record("event", new { kind = "target window minimized", hwnd = HwndText(e.Hwnd), title = e.Title });
            CancelWork();
            _awaitingRestore = e.Hwnd;
            EnterConfused(MinimizedText);
            return;
        }

        OnWindowEvent("window minimized", e);
    }

    /// <summary>True when a foreground change is the minimized target window coming back (it then resumes the step).</summary>
    private bool TryRestore(ScreenWindowEventArgs e)
    {
        if (_awaitingRestore == 0 || e.Hwnd != _awaitingRestore)
        {
            return false;
        }

        Restore();
        return true;
    }

    /// <summary>The minimized target window is back: point at the step again (rescan, no model call unless it moved away).</summary>
    private void Restore()
    {
        _awaitingRestore = 0;
        if (State != SessionState.Confused || _step is not { } step)
        {
            return;
        }

        _trace.Record("restored", new { instruction = step.Instruction });
        var work = NewWork();
        _ = GuardAsync(() => ResumeStepAsync(step, null, work), work);
    }

    private void ScheduleRelocate(PixelRect windowRect)
    {
        _relocate?.Cancel();
        _relocate?.Dispose();
        _watch ??= new CancellationTokenSource();
        _relocate = CancellationTokenSource.CreateLinkedTokenSource(_watch.Token);
        _ = RelocateAsync(windowRect, _relocate.Token);
    }

    /// <summary>Finds the target again after its window moved (or, with a scroll hint, after anything happened).</summary>
    private async Task RelocateAsync(PixelRect windowRect, CancellationToken token)
    {
        try
        {
            await System.Threading.Tasks.Task.Delay(MoveDebounce, _clock, token);
            if (State != SessionState.Waiting || _target is not { } target || _step is not { } step)
            {
                return;
            }

            var previousWindow = target.WindowRect;
            _target = target = target with { WindowRect = windowRect };
            if (target.Element is not { } element)
            {
                // A text or point target has no id to look up: it moves with its window.
                var moved = target.Rect.Offset(windowRect.Left - previousWindow.Left, windowRect.Top - previousWindow.Top);
                await ShowTargetAtAsync(step, moved, token);
                return;
            }

            ElementLocation? location;
            using (var permit = _services.Gate.TryAcquire())
            {
                if (permit is null)
                {
                    return;
                }

                location = await _services.Observer.TryLocateAsync(element, target.Window, permit, token);
            }

            if (token.IsCancellationRequested || State != SessionState.Waiting)
            {
                return;
            }

            if (location is null)
            {
                TargetLost(step);
            }
            else if (location.Offscreen || location.Rect.IsEmpty || !location.Rect.Intersects(windowRect))
            {
                await ShowScrollHintAsync(step, windowRect, token);
            }
            else
            {
                await ShowTargetAtAsync(step, location.Rect, token);
            }
        }
        catch (OperationCanceledException)
        {
            // A newer move, a verification or a pause took over.
        }
        catch (ScreenObservationException ex)
        {
            _trace.Record("relocate-error", new { message = ex.Message });
        }
    }

    /// <summary>The target is visible at <paramref name="rect"/>: move the pet and the ring there if anything changed.</summary>
    private async Task ShowTargetAtAsync(StepResponse step, PixelRect rect, CancellationToken token)
    {
        var target = _target!;
        if (rect == target.Rect && !_scrollHint)
        {
            return;
        }

        var dx = rect.Left - target.Rect.Left;
        var dy = rect.Top - target.Rect.Top;
        IReadOnlyList<PixelRect> avoid = [.. target.Avoid.Select(a => a.Offset(dx, dy))];
        _target = target with { Rect = rect, Avoid = avoid };
        _scrollHint = false;
        _trace.Record("target-moved", new { rect });
        await MoveAndShowAsync(step, rect, avoid, token);
    }

    /// <summary>
    /// The target is scrolled out of view: say so (with the direction when known) and ring the scroll bar of its scrollable
    /// container, else that container's scrolling edge, else the window's.
    /// </summary>
    private async Task ShowScrollHintAsync(StepResponse step, PixelRect windowRect, CancellationToken token)
    {
        _scrollHint = true;
        var found = await FindScrollTargetAsync(token);
        if (token.IsCancellationRequested || State != SessionState.Waiting)
        {
            return;
        }

        var ring = found is { IsScrollBar: true } bar ? bar.Rect : ScrollEdge(found?.Rect ?? windowRect);
        var label = step.Target?.Text is { Length: > 0 } text ? text : _target?.Label ?? "it";
        var direction = found?.Direction switch
        {
            > 0 => " down",
            < 0 => " up",
            _ => string.Empty,
        };
        var hint = step with { Instruction = $"Scroll{direction} until you see {label}.", Action = StepAction.Scroll, ActionDetail = null };
        _trace.Record("scroll-hint", new { label, rect = ring, via = found is null ? "window edge" : found.IsScrollBar ? "scroll bar" : "container edge" });
        await MoveAndShowAsync(hint, ring, [], token);
    }

    /// <summary>The scroll bar (or scrollable container) of the target, by one UI Automation lookup; null when unknown.</summary>
    private async Task<ScrollTarget?> FindScrollTargetAsync(CancellationToken token)
    {
        if (_target?.Element is not { } element)
        {
            return null;
        }

        try
        {
            using var permit = _services.Gate.TryAcquire();
            return permit is null ? null : await _services.Observer.FindScrollTargetAsync(element, permit, token);
        }
        catch (ScreenObservationException ex)
        {
            _trace.Record("scroll-target-error", new { message = ex.Message });
            return null;
        }
    }

    /// <summary>A strip along the right edge of <paramref name="rect"/>, where a scroll bar usually is.</summary>
    private PixelRect ScrollEdge(PixelRect rect)
    {
        var dpi = _shownOn?.Monitor.Dpi ?? ScreenGeometry.BaseDpi;
        var width = ScreenGeometry.ToPixels(14, dpi);
        var inset = ScreenGeometry.ToPixels(4, dpi);
        return new PixelRect(rect.Right - width - inset, rect.Top + (rect.Height / 4), width, Math.Max(width, rect.Height / 2));
    }

    private async Task MoveAndShowAsync(StepResponse shown, PixelRect rect, IReadOnlyList<PixelRect> avoid, CancellationToken token)
    {
        // The window moved since the last observation: its density map no longer lines up, so none is used.
        await _services.Mover.MoveBesideAsync(rect, avoid, clutter: null, token);
        if (token.IsCancellationRequested || State != SessionState.Waiting)
        {
            return;
        }

        _ready = new StepReadyEventArgs(shown, rect, avoid);
        StepReady?.Invoke(this, _ready);
    }

    /// <summary>The target vanished after its window changed: say so, rescan once, and re-plan if it is still not there.</summary>
    private void TargetLost(StepResponse step)
    {
        _trace.Record("target-lost", new { instruction = step.Instruction });
        Rerouted?.Invoke(this, new ReroutedEventArgs(LostText, RerouteReason.LostTarget));
        var work = NewWork();
        _ = GuardAsync(() => ResumeStepAsync(step, null, work), work);
    }

    /// <summary>(Re)starts the quiet-time timer; an earlier nudge ends, and change detection resumes.</summary>
    private void RestartNudge()
    {
        _nudge?.Cancel();
        _nudge?.Dispose();
        _watch ??= new CancellationTokenSource();
        _nudge = CancellationTokenSource.CreateLinkedTokenSource(_watch.Token);
        if (_nudged)
        {
            _nudged = false;
            _events.SetChangeDetection(State == SessionState.Waiting);
        }

        _ = NudgeAsync(_nudge.Token);
    }

    private async Task NudgeAsync(CancellationToken token)
    {
        try
        {
            await System.Threading.Tasks.Task.Delay(NudgeAfter, _clock, token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (token.IsCancellationRequested || State != SessionState.Waiting || _nudged)
        {
            return;
        }

        // Nothing happened for a while: say so once, and stop sampling until a window event wakes the watch again.
        _nudged = true;
        _events.SetChangeDetection(false);
        _trace.Record("nudge", new { afterSeconds = NudgeAfter.TotalSeconds });
        Nudge?.Invoke(this, new GuidanceMessageEventArgs(NudgeText));
    }

    private void CancelWatchTimers()
    {
        _relocate?.Cancel();
        _relocate?.Dispose();
        _relocate = null;
        _nudge?.Cancel();
        _nudge?.Dispose();
        _nudge = null;
    }

    private void ResetWatching()
    {
        CancelWatchTimers();
        _awaitingRestore = 0;
        _scrollHint = false;
        _nudged = false;
    }
}
