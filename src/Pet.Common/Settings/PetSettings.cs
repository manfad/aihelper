using Pet.Common.Geometry;

namespace Pet.Common.Settings;

/// <summary>User settings persisted between runs. M0 holds only what the pet shell needs.</summary>
public sealed record PetSettings
{
    /// <summary>Last drop position of the pet window (top-left, physical pixels); null means "use the default spot".</summary>
    public PixelPoint? PetPosition { get; init; }

    /// <summary>Whether the pet window lets mouse clicks pass through to the windows below.</summary>
    public bool ClickThrough { get; init; }
}
