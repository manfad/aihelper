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

    /// <summary>Model provider: <c>Anthropic</c> (default) or <c>Replay</c> (offline, canned steps).</summary>
    public string Provider { get; init; } = "Anthropic";

    /// <summary>Anthropic model id (no date suffix).</summary>
    public string AnthropicModel { get; init; } = "claude-opus-5-5";

    /// <summary>Replay scenario name, looked up as <c>scenarios/&lt;name&gt;</c> next to the app.</summary>
    public string ReplayScenario { get; init; } = "wallpaper-replay";

    /// <summary>Optional explicit replay scenario folder (overrides <see cref="ReplayScenario"/>).</summary>
    public string? ReplayFolder { get; init; }

    /// <summary>
    /// Per-provider consent to send screenshots off the device (<c>CloudConsent.Anthropic = true</c>). Asked before the
    /// first session with a cloud provider; local providers need none.
    /// </summary>
    public IReadOnlyDictionary<string, bool> CloudConsent { get; init; } = new Dictionary<string, bool>();
}
