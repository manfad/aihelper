using System.ComponentModel;
using Pet.App.Animation;
using Pet.App.ViewModels;
using Pet.Engine;

namespace Pet.App.Shell;

/// <summary>
/// Maps engine and shell events to animation states (plan section 3.3) and tells the sprite player:
/// Planning / Locating = Thinking, Moving = Moving, Waiting = Pointing, Clarifying / Confused = Confused,
/// Paused = Paused, task complete = Celebrate briefly. Outside a session: thinking while a debug scan runs, otherwise
/// listening (bubble open) or idle.
/// </summary>
internal sealed class PetAnimationDirector
{
    private static readonly TimeSpan CelebrateFor = TimeSpan.FromSeconds(1.6);

    private readonly SpritePlayer _player;
    private readonly GuidanceEngine _engine;
    private readonly ShellViewModel _vm;
    private bool _pointingCancelled;

    /// <summary>Subscribes to <paramref name="engine"/> and <paramref name="vm"/>.</summary>
    public PetAnimationDirector(SpritePlayer player, GuidanceEngine engine, ShellViewModel vm)
    {
        _player = player;
        _engine = engine;
        _vm = vm;
        engine.StateChanged += (_, _) =>
        {
            _pointingCancelled = false;
            Apply();
        };
        engine.TaskComplete += (_, _) => _player.PlayFor(AnimationState.Celebrate, CelebrateFor, Rest);
        vm.PropertyChanged += OnViewModelChanged;
        _player.Play(Rest);
    }

    /// <summary>The user dragged the pet away while it pointed: stop pointing until the next state change.</summary>
    public void CancelPointing()
    {
        _pointingCancelled = true;
        Apply();
    }

    /// <summary>Where the pet settles outside a session.</summary>
    private AnimationState Rest => _vm.IsScanning
        ? AnimationState.Thinking
        : _vm.IsBubbleOpen ? AnimationState.Listening : AnimationState.Idle;

    private AnimationState Current => _engine.State switch
    {
        SessionState.Planning or SessionState.Locating => AnimationState.Thinking,
        SessionState.Moving => AnimationState.Moving,
        SessionState.Waiting => _pointingCancelled ? Rest : AnimationState.Pointing,
        SessionState.Clarifying or SessionState.Confused => AnimationState.Confused,
        SessionState.Paused => _vm.IsScanning ? AnimationState.Thinking : AnimationState.Paused,
        _ => Rest,
    };

    private void Apply()
    {
        // A celebration finishes on its own timer.
        if (_player.State == AnimationState.Celebrate && _engine.State == SessionState.Idle)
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
