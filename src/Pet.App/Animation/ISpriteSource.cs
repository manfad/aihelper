using System.Windows;

namespace Pet.App.Animation;

/// <summary>
/// Something that can draw the character in any <see cref="AnimationState"/>. Implementations are
/// interchangeable: the vector placeholder today, PNG sprite sheets later (frame = elapsed / frame length).
/// </summary>
public interface ISpriteSource
{
    /// <summary>The element to host in the pet window.</summary>
    UIElement View { get; }

    /// <summary>
    /// Draws <paramref name="state"/> as it looks <paramref name="elapsed"/> after the state was entered.
    /// Called on the UI thread once per frame, so it must be cheap and must not block.
    /// </summary>
    void Render(AnimationState state, TimeSpan elapsed);
}
