using Pet.Common.Perception;
using Pet.Engine.Targeting;

namespace Pet.Engine;

/// <summary>The pet asks whether to widen a window or region scope to the whole screen.</summary>
/// <param name="question">The question, phrased for the user.</param>
public sealed class ScopeQuestionEventArgs(string question) : EventArgs
{
    /// <summary>The question.</summary>
    public string Question { get; } = question;
}

/// <summary>
/// Scope widening (plan sections 1 and 5.2). In a window or region scope the task often leaves the shared area:
/// <list type="bullet">
/// <item>While a step is shown, a window outside the scope comes to the foreground (a window of another app in window
/// scope, or one that does not touch the region): "A new window opened — include it?". Windows the scoped app opens are
/// in scope already and never ask.</item>
/// <item>The model's target cannot be found in the shared area: "What you need may be outside the area I'm watching —
/// include the whole screen?".</item>
/// </list>
/// The engine only asks (<see cref="ScopeQuestion"/>, state Clarifying); the shell owns the scope. Include: the shell
/// switches to Screen for the rest of the session, then calls <see cref="AnswerScope"/> with true, and the step is checked
/// again (new window) or planned again (target outside). Ignore: the step stays (new window, which is not asked about
/// again) or the original reason is shown (target outside).
/// </summary>
public sealed partial class GuidanceEngine
{
    /// <summary>The question when a window outside the scope comes to the foreground.</summary>
    public const string NewWindowQuestion = "A new window opened — include it?";

    /// <summary>The question when the step's target is not in the shared area.</summary>
    public const string OutsideQuestion = "What you need may be outside the area I'm watching — include the whole screen?";

    private readonly HashSet<nint> _scopeIgnored = [];
    private ScopeAsk? _scopeAsk;

    /// <summary>Raised (state Clarifying) to ask whether to widen the scope to the whole screen; answer with <see cref="AnswerScope"/>.</summary>
    public event EventHandler<ScopeQuestionEventArgs>? ScopeQuestion;

    /// <summary>
    /// Answers the pending scope question. <paramref name="include"/> true means the shell has already switched the scope to
    /// Screen; false keeps the scope.
    /// </summary>
    public void AnswerScope(bool include) => Run(() =>
    {
        if (State != SessionState.Clarifying || _scopeAsk is not { } ask)
        {
            return;
        }

        _scopeAsk = null;
        _trace.Record("scope-answer", new { include, kind = ask.NewWindow ? "new window" : "target outside" });
        if (!include)
        {
            if (ask.NewWindow && _ready is { } ready)
            {
                _scopeIgnored.Add(ask.Window);
                TransitionTo(SessionState.Waiting);
                StepReady?.Invoke(this, ready);
                return;
            }

            EnterConfused(ask.Fallback ?? "I couldn't find that in the area I'm watching.");
            return;
        }

        _notes.Add("The user widened the scope to the whole screen.");
        if (ask.NewWindow && _ready is { } shown)
        {
            // The new window may be the user doing the step (or going elsewhere): show the step again and check.
            TransitionTo(SessionState.Waiting);
            StepReady?.Invoke(this, shown);
            OnTrigger("a new window was included");
            return;
        }

        StartPlanning();
    });

    /// <summary>True when a foreground change is a window outside a narrow scope while a step is shown (the pet then asks).</summary>
    private bool TryAskAboutWindow(ScreenWindowEventArgs e)
    {
        if (State != SessionState.Waiting || _ready is null || _lastObservation?.Screen is not { } screen
            || screen.Scope is Scope.Screen || _scopeIgnored.Contains(e.Hwnd) || screen.Windows.Any(w => w.Hwnd == e.Hwnd))
        {
            return false;
        }

        var outside = screen.Scope switch
        {
            // Windows of the picked app (menus, dialogs it opens) are in scope; another app's are not.
            Scope.Window picked => screen.Windows.FirstOrDefault(w => w.Hwnd == picked.Hwnd) is not { } scoped
                || !string.Equals(scoped.Process, e.Process, StringComparison.OrdinalIgnoreCase),
            Scope.Region => !e.Rect.IsEmpty && !e.Rect.Intersects(screen.Area),
            _ => false,
        };
        if (!outside)
        {
            return false;
        }

        _trace.Record("event", new { kind = "foreground outside scope", hwnd = HwndText(e.Hwnd), title = e.Title, process = e.Process });
        AskScope(new ScopeAsk(NewWindowQuestion, NewWindow: true, e.Hwnd, Fallback: null));
        return true;
    }

    /// <summary>True when a missing target in a narrow scope becomes a scope question instead of Confused.</summary>
    private bool TryAskAboutMissing(TargetResolution.Missing missing, ScreenModel screen)
    {
        if (screen.Scope is Scope.Screen)
        {
            return false;
        }

        AskScope(new ScopeAsk(OutsideQuestion, NewWindow: false, Window: 0, missing.Reason));
        return true;
    }

    private void AskScope(ScopeAsk ask)
    {
        _scopeAsk = ask;
        _trace.Record("scope-question", new { question = ask.Question, kind = ask.NewWindow ? "new window" : "target outside" });
        TransitionTo(SessionState.Clarifying);
        ScopeQuestion?.Invoke(this, new ScopeQuestionEventArgs(ask.Question));
    }

    private void ResetScope()
    {
        _scopeAsk = null;
        _scopeIgnored.Clear();
    }

    /// <summary>A pending scope question.</summary>
    /// <param name="Question">What was asked.</param>
    /// <param name="NewWindow">True for a new window outside the scope, false for a target not found inside it.</param>
    /// <param name="Window">The new window (zero for a missing target).</param>
    /// <param name="Fallback">What to say when the user keeps the scope (missing target).</param>
    private sealed record ScopeAsk(string Question, bool NewWindow, nint Window, string? Fallback);
}
