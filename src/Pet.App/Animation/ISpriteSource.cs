using System.Windows;

namespace Pet.App.Animation;

/// <summary>
/// Something that can draw the character in any <see cref="AnimationState"/>: the vector placeholder, a PNG sprite
/// pack, or a <see cref="SpriteStage"/> that composes one with effects. A source knows poses, never the engine.
/// </summary>
public interface ISpriteSource
{
    /// <summary>
    /// The element to host: a <see cref="SpriteStage.DesignSize"/> DIP square. A pack draws its character facing right
    /// (its pointing hand on the right); the stage mirrors it when the pet faces left.
    /// </summary>
    UIElement View { get; }

    /// <summary>Where the effect anchors are while <paramref name="state"/> is drawn, in percent of the square, in <see cref="View"/>'s own coordinates.</summary>
    SpriteAnchors AnchorsFor(AnimationState state);

    /// <summary>
    /// Draws <paramref name="state"/> as it looks <paramref name="elapsed"/> after the state was entered (zero on every
    /// entry, so a source can tell a fresh entry from the next frame). Called on the UI thread once per frame, so it must
    /// be cheap and must not block.
    /// </summary>
    void Render(AnimationState state, TimeSpan elapsed);
}
