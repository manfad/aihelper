using System.ComponentModel;
using Pet.App.Animation;
using Pet.App.ViewModels;
using Pet.Engine;

namespace Pet.App.Shell;

/// <summary>
/// Maps engine and shell events to animation states (plan section 3.3) and tells the sprite player.
/// M0 rules: bubble open = Listening; a request = Thinking for 1.5 s (fake, no model), then back to rest;
/// Pause = Paused; Stop = Idle.
/// </summary>
internal sealed class PetAnimationDirector
{
    private static readonly TimeSpan FakeThinking = TimeSpan.FromSeconds(1.5);

    private readonly SpritePlayer _player;
    private readonly ShellViewModel _vm;

    /// <summary>Subscribes to <paramref name="engine"/> and <paramref name="vm"/>.</summary>
    public PetAnimationDirector(SpritePlayer player, GuidanceEngine engine, ShellViewModel vm)
    {
        _player = player;
        _vm = vm;
        engine.Asked += (_, _) => _player.PlayFor(AnimationState.Thinking, FakeThinking, Rest);
        engine.StateChanged += (_, e) => _player.Play(e.Current switch
        {
            SessionState.Paused => AnimationState.Paused,
            SessionState.Idle => AnimationState.Idle,
            _ => Rest,
        });
        vm.PropertyChanged += OnViewModelChanged;
        _player.Play(Rest);
    }

    /// <summary>Where the pet settles when nothing is happening.</summary>
    private AnimationState Rest => _vm.IsBubbleOpen ? AnimationState.Listening : AnimationState.Idle;

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(ShellViewModel.IsBubbleOpen) || _vm.SessionState == SessionState.Paused)
        {
            return;
        }

        _player.Play(Rest);
    }
}
