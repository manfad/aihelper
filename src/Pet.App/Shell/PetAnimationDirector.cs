using System.ComponentModel;
using System.Windows.Threading;
using Pet.App.Animation;
using Pet.App.ViewModels;
using Pet.Engine;

namespace Pet.App.Shell;

/// <summary>
/// Maps engine and shell events to animation states (plan section 3.3) and tells the sprite player:
/// Planning / Locating = Thinking, Moving = Moving, Waiting and Verifying = Pointing (the pet keeps still while the user
/// works and while it checks), Clarifying / Confused = Confused, Paused = Paused. Short flashes on top: Celebrate when a
/// step is verified or the task is done, Confused when the route changed (off-route, a dialog, a lost target); after a
/// flash the state's own animation returns (Pointing once the new step is ready). Outside a session: thinking while a
/// debug scan runs, otherwise listening (bubble open) or idle.
/// </summary>
internal sealed class PetAnimationDirector
{
    private static readonly TimeSpan CelebrateFor = TimeSpan.FromSeconds(1.6);
    private static readonly TimeSpan StepCelebrateFor = TimeSpan.FromSeconds(1.2);
    private static readonly TimeSpan ConfusedFor = TimeSpan.FromSeconds(1.2);

    private readonly SpritePlayer _player;
    private readonly GuidanceEngine _engine;
    private readonly ShellViewModel _vm;
    private readonly DispatcherTimer _flash;
    private static readonly TimeSpan PoutFor = TimeSpan.FromSeconds(2);

    private bool _pointingCancelled;
    private bool _hovered;
    private bool _dragging;

    /// <summary>Subscribes to <paramref name="engine"/> and <paramref name="vm"/>.</summary>
    public PetAnimationDirector(SpritePlayer player, GuidanceEngine engine, ShellViewModel vm)
    {
        _player = player;
        _engine = engine;
        _vm = vm;
        _flash = new DispatcherTimer(DispatcherPriority.Normal);
        _flash.Tick += (_, _) =>
        {
            _flash.Stop();
            Apply();
        };
        engine.StateChanged += (_, e) =>
        {
            _pointingCancelled = false;
            if (e.Current is SessionState.Paused)
            {
                // Pause shows at once, whatever was flashing.
                _flash.Stop();
            }

            Apply();
        };
        engine.TaskComplete += (_, _) => Flash(AnimationState.Celebrate, CelebrateFor);
        engine.Celebrate += (_, _) => Flash(AnimationState.Celebrate, StepCelebrateFor);
        engine.Rerouted += (_, _) => Flash(AnimationState.Confused, ConfusedFor);
        vm.PropertyChanged += OnViewModelChanged;
        _player.Play(Rest);
    }

    /// <summary>The user dragged the pet away while it pointed: stop pointing until the next state change.</summary>
    public void CancelPointing()
    {
        _pointingCancelled = true;
        Apply();
    }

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

    /// <summary>Clicked too often: a two-second pout, then whatever the state calls for.</summary>
    public void Pout() => Flash(AnimationState.Annoyed, PoutFor);

    /// <summary>Where the pet settles outside a session.</summary>
    private AnimationState Rest => _vm.IsScanning
        ? AnimationState.Thinking
        : _vm.IsBubbleOpen || _hovered ? AnimationState.Listening : AnimationState.Idle;

    private AnimationState Current => _dragging ? AnimationState.Moving : _engine.State switch
    {
        SessionState.Planning or SessionState.Locating => AnimationState.Thinking,
        SessionState.Moving => AnimationState.Moving,
        SessionState.Waiting or SessionState.Verifying => _pointingCancelled ? Rest : AnimationState.Pointing,
        SessionState.Clarifying or SessionState.Confused => AnimationState.Confused,
        SessionState.Paused => _vm.IsScanning ? AnimationState.Thinking : AnimationState.Paused,
        _ => Rest,
    };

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
        if (e.PropertyName is nameof(ShellViewModel.IsBubbleOpen) or nameof(ShellViewModel.IsScanning))
        {
            Apply();
        }
    }
}
