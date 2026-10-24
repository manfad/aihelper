using Pet.App.Animation;
using Pet.App.Views;

namespace Pet.App.Shell;

/// <summary>
/// The pet's reactions to the user's hand (after claude-musume): hover → a happy look at rest; click → squash-and-bounce
/// and a heart (the bubble still toggles, wired elsewhere); five clicks within three seconds → a two-second pout; drag →
/// the drag pose, the body leaning with the speed; drop → a settle bounce. It only connects the window's input to the
/// stage's motion and effects and to the director's state; none of them knows about the others.
/// </summary>
internal sealed class PetReactions
{
    private const int PoutClicks = 5;
    private static readonly TimeSpan PoutWindow = TimeSpan.FromSeconds(3);

    private readonly Queue<long> _clicks = new();

    /// <summary>Wires <paramref name="pet"/>'s input to <paramref name="stage"/> and <paramref name="director"/>.</summary>
    public PetReactions(PetWindow pet, SpriteStage stage, PetAnimationDirector director)
    {
        pet.HoverChanged += (_, over) => director.Hovered = over;
        pet.Clicked += (_, _) =>
        {
            stage.Squash();
            stage.Effects.Heart();
            if (CountClick())
            {
                director.Pout();
            }
        };
        pet.DragStarted += (_, _) =>
        {
            stage.DragVelocity = 0;
            director.Dragging = true;
        };
        pet.DragMoved += (_, velocity) => stage.DragVelocity = velocity;
        pet.Dropped += (_, _) =>
        {
            director.Dragging = false;
            stage.Settle();
        };
    }

    /// <summary>Records a click; true on the fifth within three seconds (the count then starts over).</summary>
    private bool CountClick()
    {
        var now = Environment.TickCount64;
        _clicks.Enqueue(now);
        while (_clicks.Count > 0 && now - _clicks.Peek() > PoutWindow.TotalMilliseconds)
        {
            _clicks.Dequeue();
        }

        if (_clicks.Count < PoutClicks)
        {
            return false;
        }

        _clicks.Clear();
        return true;
    }
}
