using System.Diagnostics;
using System.Windows.Threading;

namespace Pet.App.Animation;

/// <summary>
/// Plays an <see cref="ISpriteSource"/>: holds the current state, advances frames on a
/// <see cref="DispatcherTimer"/>, and supports timed states that fall back to a follow-up state.
/// It knows states, not characters, and each tick is a single cheap render call, so it never blocks.
/// </summary>
public sealed class SpritePlayer : IDisposable
{
    private readonly ISpriteSource _source;
    private readonly DispatcherTimer _timer;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private TimeSpan _enteredAt;
    private TimeSpan? _duration;
    private AnimationState _then;

    /// <summary>Creates a player that renders <paramref name="source"/> every <paramref name="frameInterval"/>.</summary>
    public SpritePlayer(ISpriteSource source, TimeSpan frameInterval)
    {
        _source = source;
        _timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = frameInterval };
        _timer.Tick += (_, _) => Tick();
    }

    /// <summary>The state currently shown.</summary>
    public AnimationState State { get; private set; } = AnimationState.Idle;

    /// <summary>Raised after the state changes (including timed fall-backs).</summary>
    public event EventHandler<AnimationState>? StateChanged;

    /// <summary>Starts the frame timer.</summary>
    public void Start()
    {
        _timer.Start();
        Tick();
    }

    /// <summary>Stops the frame timer; the last frame stays on screen.</summary>
    public void Stop() => _timer.Stop();

    /// <summary>Switches to <paramref name="state"/> and stays there.</summary>
    public void Play(AnimationState state) => Enter(state, null, state);

    /// <summary>Shows <paramref name="state"/> for <paramref name="duration"/>, then switches to <paramref name="then"/>.</summary>
    public void PlayFor(AnimationState state, TimeSpan duration, AnimationState then) => Enter(state, duration, then);

    /// <inheritdoc />
    public void Dispose() => _timer.Stop();

    private void Enter(AnimationState state, TimeSpan? duration, AnimationState then)
    {
        var changed = state != State;
        State = state;
        _duration = duration;
        _then = then;
        _enteredAt = _clock.Elapsed;
        _source.Render(State, TimeSpan.Zero);
        if (changed)
        {
            StateChanged?.Invoke(this, state);
        }
    }

    private void Tick()
    {
        var elapsed = _clock.Elapsed - _enteredAt;
        if (_duration is { } duration && elapsed >= duration)
        {
            Play(_then);
            return;
        }

        _source.Render(State, elapsed);
    }
}
