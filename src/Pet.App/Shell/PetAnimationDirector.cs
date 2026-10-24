using System.ComponentModel;
using Pet.App.Animation;
using Pet.App.ViewModels;
using Pet.Engine;

namespace Pet.App.Shell;

/// <summary>
/// Maps engine and shell events to animation states (plan section 3.3) and tells the sprite player.
/// M0 rules: bubble open = Listening; a request = Thinking for 1.5 s (fake, no model), then back to rest;
/// Pause = Paused; Stop = Idle. M1: a debug scan = Thinking until it finishes.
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

    /// <summary>Where the pet settles: thinking while a debug scan runs, otherwise listening or idle.</summary>
    private AnimationState Rest => _vm.IsScanning
        ? AnimationState.Thinking
        : _vm.IsBubbleOpen ? AnimationState.Listening : AnimationState.Idle;

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is not (nameof(ShellViewModel.IsBubbleOpen) or nameof(ShellViewModel.IsScanning)))
        {
            return;
        }

        _player.Play(_vm.SessionState == SessionState.Paused && !_vm.IsScanning ? AnimationState.Paused : Rest);
    }
}
