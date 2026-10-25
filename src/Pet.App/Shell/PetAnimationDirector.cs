using System.ComponentModel;
using System.Diagnostics;
using System.Windows.Threading;
using Pet.App.Animation;
using Pet.App.ViewModels;
using Pet.Common.Reasoning;
using Pet.Common.Settings;
using Pet.Engine;

namespace Pet.App.Shell;

/// <summary>
/// The pet's character in one place: maps engine and shell events to animation states (plan section 3.3) and says the
/// matching line from <see cref="Voice"/> in the step card, both from the same event.
/// <list type="bullet">
/// <item>States: Planning / Locating / Acting = Thinking, Moving = Moving, Waiting, Verifying and Proposing = Pointing (the
/// pet keeps still while the user works, while it checks, and while it offers an action), Clarifying / Confused =
/// Confused, Paused = Paused. An action that failed, timed out or was stopped flashes Confused. Outside a session:
/// thinking while a debug scan runs, grooving while music plays (<c>/play</c>), otherwise listening (bubble open or
/// pointer over the pet) or idle. Being carried
/// shows the drag pose whatever else is going on.</item>
/// <item>Flashes on top, each with its line: Celebrate when a step is verified ("Nice.") or the task is done ("All
/// done!"), Confused when the route changed ("Different route, that's fine — from here…") or a task cannot start, a
/// pout after too many clicks; afterwards the state's own animation returns. A nudge restarts the pointing wiggle.</item>
/// <item>Lines: a greeting at start, a short preface before each new step's instruction (the model's words follow,
/// never replaced), pause / resume, and a goodbye on quit. Never chatty while the user works: idle lines only at rest
/// with no session, at most one per the character's chatter interval (20 minutes by default), and only when its idle
/// chatter option is on (<see cref="PackBehaviour.IdleChatter"/>).</item>
/// </list>
/// </summary>
internal sealed class PetAnimationDirector
{
    private static readonly TimeSpan CelebrateFor = TimeSpan.FromSeconds(1.6);
    private static readonly TimeSpan StepCelebrateFor = TimeSpan.FromSeconds(1.2);
    private static readonly TimeSpan ConfusedFor = TimeSpan.FromSeconds(1.2);
    private static readonly TimeSpan PoutFor = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan GoodbyeFor = TimeSpan.FromSeconds(1.2);

    private readonly SpritePlayer _player;
    private readonly GuidanceEngine _engine;
    private readonly ShellViewModel _vm;
    private readonly Func<PackBehaviour> _behaviour;
    private readonly Voice _voice = new();
    private readonly DispatcherTimer _flash;
    private readonly DispatcherTimer _idleCheck;
    private readonly Stopwatch _sinceIdleLine = Stopwatch.StartNew();
    private bool _pointingCancelled;
    private bool _hovered;
    private bool _dragging;
    private StepResponse? _lastStep;
    private string? _lastPreface;

    /// <summary>Subscribes to <paramref name="engine"/> and <paramref name="vm"/> and greets.</summary>
    /// <param name="player">The sprite player.</param>
    /// <param name="engine">The guidance engine.</param>
    /// <param name="vm">The shell view model (the step card).</param>
    /// <param name="behaviour">The current character's options (idle chatter and how often).</param>
    public PetAnimationDirector(SpritePlayer player, GuidanceEngine engine, ShellViewModel vm, Func<PackBehaviour> behaviour)
    {
        _player = player;
        _engine = engine;
        _vm = vm;
        _behaviour = behaviour;
        _flash = new DispatcherTimer(DispatcherPriority.Normal);
        _flash.Tick += (_, _) =>
        {
            _flash.Stop();
            Apply();
        };
        _idleCheck = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMinutes(1) };
        _idleCheck.Tick += (_, _) => MaybeSayIdleLine();
        _idleCheck.Start();

        engine.StateChanged += (_, e) => OnStateChanged(e.Previous, e.Current);
        engine.StepReady += (_, e) => OnStepReady(e.Step);
        engine.Celebrate += (_, e) =>
        {
            Flash(AnimationState.Celebrate, StepCelebrateFor);
            var remark = e.Message == GuidanceEngine.DoneText ? null : e.Message;
            _vm.ShowFeedbackLine(Voice.Join(_voice.Pick(Voice.Verified), remark), FeedbackLength.Brief);
        };
        engine.TaskComplete += (_, e) =>
        {
            Flash(AnimationState.Celebrate, CelebrateFor);
            var words = e.Message == GuidanceEngine.AllDoneText ? null : e.Message;
            _vm.ShowLine(Voice.Join(_voice.Pick(Voice.TaskComplete), words));
        };
        engine.Rerouted += (_, e) =>
        {
            Flash(AnimationState.Confused, ConfusedFor);
            var line = e.Reason switch
            {
                RerouteReason.OffRoute => Voice.Join(_voice.Pick(Voice.OffRoute), e.Message),
                RerouteReason.Dialog => Voice.Join(_voice.Pick(Voice.Dialog), e.Message),
                _ => e.Message,
            };
            _vm.ShowFeedbackLine(line, FeedbackLength.Long);
        };
        engine.Confused += (_, e) =>
        {
            if (_engine.State != SessionState.Confused)
            {
                // A task that cannot start (no provider): the session stays idle, so the look is a flash.
                Flash(AnimationState.Confused, ConfusedFor);
            }

            _vm.ShowLine(Voice.Join(_voice.Pick(Voice.Confused), e.Message));
        };
        engine.Nudge += (_, e) =>
        {
            if (_player.State == AnimationState.Pointing && !_flash.IsEnabled)
            {
                // "Over here": the pointing pose starts again with its wiggle.
                _player.Restart(AnimationState.Pointing);
            }

            // The engine's own nudge is said in the pet's words; the model's (or an error) is shown as it is.
            _vm.ShowFeedbackLine(e.Message == GuidanceEngine.NudgeText ? _voice.Pick(Voice.Nudge) : e.Message, FeedbackLength.UntilNextState);
        };

        // An action the pet ran (M7): thinking while it runs (the state), confused when it failed, timed out or was
        // stopped; a success celebrates only once the step is verified (the Celebrate event above).
        engine.ActionFinished += (_, e) =>
        {
            if (e.Outcome.Decision is ActionDecision.Allowed or ActionDecision.Edited && !e.Outcome.Succeeded)
            {
                Flash(AnimationState.Confused, ConfusedFor);
                _vm.ShowFeedbackLine(_voice.Pick(Voice.ActionFailed), FeedbackLength.Long);
            }
        };
        engine.ActionBlocked += (_, e) =>
        {
            // A refused edit is explained inside the approval card, which stays open.
            if (_engine.State != SessionState.Proposing)
            {
                _vm.ShowFeedbackLine(e.Reason, FeedbackLength.Long);
            }
        };

        // A privacy auto-pause says why in the card; the pause line would only repeat it.
        engine.AutoPaused += (_, _) => _vm.ClearFeedbackLine();
        vm.PropertyChanged += OnViewModelChanged;
        _player.Play(Rest);
        _vm.ShowLine(_voice.Pick(Voice.Greeting));
    }

    /// <summary>Raised after an idle line was put in the card; the shell shows the bubble without taking focus.</summary>
    public event EventHandler? Chatted;

    /// <summary>The pointer is over the pet: at rest it looks up happily (Listening).</summary>
    public bool Hovered
    {
        get => _hovered;
        set
        {
            _hovered = value;
            Apply();
        }
    }

    /// <summary>The user is carrying the pet: the drag pose (Moving), whatever else is going on.</summary>
    public bool Dragging
    {
        get => _dragging;
        set
        {
            _dragging = value;
            if (value)
            {
                // Being picked up interrupts a flash.
                _flash.Stop();
            }

            Apply();
        }
    }

    /// <summary>Where the pet settles outside a session.</summary>
    private AnimationState Rest => _vm.IsScanning || _vm.IsChatting
        ? AnimationState.Thinking
        : _vm.IsMusicPlaying
            ? AnimationState.Grooving
            : _vm.IsBubbleOpen || _hovered ? AnimationState.Listening : AnimationState.Idle;

    private AnimationState Current => _dragging ? AnimationState.Moving : _engine.State switch
    {
        SessionState.Planning or SessionState.Locating or SessionState.Acting => AnimationState.Thinking,
        SessionState.Moving => AnimationState.Moving,
        SessionState.Waiting or SessionState.Verifying or SessionState.Proposing => _pointingCancelled ? Rest : AnimationState.Pointing,
        SessionState.Clarifying or SessionState.Confused => AnimationState.Confused,
        SessionState.Paused => _vm.IsScanning ? AnimationState.Thinking : AnimationState.Paused,
        _ => Rest,
    };

    /// <summary>The user dragged the pet away while it pointed: stop pointing until the next state change.</summary>
    public void CancelPointing()
    {
        _pointingCancelled = true;
        Apply();
    }

    /// <summary>Clicked too often: a two-second pout, then whatever the state calls for.</summary>
    public void Pout() => Flash(AnimationState.Annoyed, PoutFor);

    /// <summary>
    /// Quitting: a one-line goodbye with a happy look. Returns how long to let the line show before the character leaves;
    /// the happy look is held for <paramref name="thenLeaveFor"/> longer, so the pose never changes while it goes.
    /// </summary>
    public TimeSpan Goodbye(TimeSpan thenLeaveFor)
    {
        _idleCheck.Stop();
        _vm.ShowLine(_voice.Pick(Voice.Goodbye));
        Flash(AnimationState.Listening, GoodbyeFor + thenLeaveFor);
        return GoodbyeFor;
    }

    private void OnStateChanged(SessionState previous, SessionState current)
    {
        _pointingCancelled = false;
        if (current is SessionState.Paused)
        {
            // Pause shows at once, whatever was flashing.
            _flash.Stop();
        }

        Apply();
        if (current == SessionState.Paused && previous.IsRunning())
        {
            _vm.ShowFeedbackLine(_voice.Pick(Voice.Paused), FeedbackLength.UntilNextState);
        }
        else if (previous == SessionState.Paused && current.IsRunning())
        {
            _vm.ShowFeedbackLine(_voice.Pick(Voice.Resumed), FeedbackLength.Brief);
        }

        if (current == SessionState.Idle)
        {
            _lastStep = null;
            _sinceIdleLine.Restart();
        }
    }

    /// <summary>A new step gets a short preface; the same step shown again (it moved, or after a pause) keeps its own.</summary>
    private void OnStepReady(StepResponse step)
    {
        if (!ReferenceEquals(step, _lastStep))
        {
            _lastStep = step;
            _lastPreface = _voice.Pick(Voice.StepReady);
        }

        _vm.ShowStep(step, _lastPreface);
    }

    /// <summary>Idle chatter: opt-in, at rest only (no session, not scanning, bubble closed), at most once per the character's chatter interval.</summary>
    private void MaybeSayIdleLine()
    {
        var options = _behaviour();
        if (!options.IdleChatter
            || _engine.State != SessionState.Idle
            || _player.State != AnimationState.Idle
            || !_vm.IsPetVisible
            || _vm.IsBubbleOpen
            || _sinceIdleLine.Elapsed < TimeSpan.FromMinutes(options.ChatterMinutes))
        {
            return;
        }

        _sinceIdleLine.Restart();
        _vm.ShowLine(_voice.Pick(Voice.Idle));
        Chatted?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Plays <paramref name="state"/> for <paramref name="duration"/>, then whatever the session state calls for.</summary>
    private void Flash(AnimationState state, TimeSpan duration)
    {
        _flash.Stop();
        _player.Restart(state);
        _flash.Interval = duration;
        _flash.Start();
    }

    private void Apply()
    {
        // A flash finishes on its own timer.
        if (_flash.IsEnabled)
        {
            return;
        }

        _player.Play(Current);
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ShellViewModel.IsBubbleOpen) or nameof(ShellViewModel.IsScanning) or nameof(ShellViewModel.IsMusicPlaying) or nameof(ShellViewModel.IsChatting))
        {
            Apply();
        }
    }
}
