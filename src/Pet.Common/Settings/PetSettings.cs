using Pet.Common.Geometry;

namespace Pet.Common.Settings;

/// <summary>User settings persisted between runs.</summary>
public sealed record PetSettings
{
    /// <summary>Last drop position of the pet window (top-left, physical pixels); null means "use the default spot".</summary>
    public PixelPoint? PetPosition { get; init; }

    /// <summary>Whether the pet window lets mouse clicks pass through to the windows below.</summary>
    public bool ClickThrough { get; init; }

    /// <summary>Windows that are blacked out and dropped from screen models (defaults suggested, user-editable from M5).</summary>
    public ExclusionRules Exclusions { get; init; } = new();

    /// <summary>
    /// Debug only: when true, each scan also writes its (blacked-out) frame and screen model to the frames folder.
    /// Off by default, so nothing captured touches disk.
    /// </summary>
    public bool SaveDebugFrames { get; init; }
}
