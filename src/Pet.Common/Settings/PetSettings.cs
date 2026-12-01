using System.Text.Json.Serialization;
using Pet.Common.Geometry;

namespace Pet.Common.Settings;

/// <summary>
/// User settings persisted between runs (plan section 8), as <c>%LOCALAPPDATA%\aihelper\config.json</c>. Secrets are
/// stored only DPAPI-protected (<c>*Protected</c>, written by <c>Pet.Privacy.SecretStore</c>); nothing here is ever logged.
/// </summary>
public sealed record PetSettings
{
    /// <summary>Last drop position of the pet window (top-left, physical pixels); null means "use the default spot".</summary>
    public PixelPoint? PetPosition { get; init; }

    /// <summary>Whether the pet window lets mouse clicks pass through to the windows below.</summary>
    public bool ClickThrough { get; init; }

    /// <summary>Windows that are blacked out and dropped from screen models (defaults suggested, user-editable).</summary>
    public ExclusionRules Exclusions { get; init; } = new();

    /// <summary>
    /// Debug only: when true, each scan also writes its (redacted) frame and screen model to the frames folder, and each
    /// session its transcript. Off by default, so nothing captured touches disk.
    /// </summary>
    public bool SaveDebugFrames { get; init; }

    /// <summary>
    /// Opt-in: once the pet points at a step, a screenshot of the scope with the pet, ring and arrow visible (exclusions
    /// still blacked out) and a JSON file describing the step and how it ended are written to the training folder. Never
    /// uploaded. Off by default.
    /// </summary>
    public bool SaveTrainingShots { get; init; }

    /// <summary>
    /// Model provider: <c>Anthropic</c> (default), <c>OpenAiCompatible</c> or <c>Replay</c> (offline, canned steps). Empty
    /// means "not chosen" (the user declined consent): nothing is captured until one is picked in Settings.
    /// </summary>
    public string Provider { get; init; } = "Anthropic";

    /// <summary>Anthropic model id (no date suffix). Sonnet 5.5 by default; Opus was too expensive for a helper that looks often.</summary>
    public string AnthropicModel { get; init; } = "claude-sonnet-5-5";

    /// <summary>True once the one-time move off the former default model (Opus) has been considered.</summary>
    public bool ModelDefaultMigrated { get; init; }

    /// <summary>True when that move changed the model; the provider page then says so until the user picks a model.</summary>
    public bool ModelSwitchedByMigration { get; init; }

    /// <summary>Anthropic API base URL; null or blank uses the SDK's default endpoint.</summary>
    public string? AnthropicEndpoint { get; init; }

    /// <summary>The Anthropic API key, DPAPI-protected (current user) and base64-encoded; null when none is stored.</summary>
    public string? AnthropicApiKeyProtected { get; init; }

    /// <summary>Base URL of an OpenAI-compatible server; requests go to <c>{endpoint}/v1/chat/completions</c>.</summary>
    public string OpenAiEndpoint { get; init; } = "http://localhost:1234";

    /// <summary>Model id on the OpenAI-compatible server (for example a vision model loaded in LM Studio or Ollama).</summary>
    public string OpenAiModel { get; init; } = string.Empty;

    /// <summary>The OpenAI-compatible API key (optional for local servers), DPAPI-protected and base64-encoded.</summary>
    public string? OpenAiApiKeyProtected { get; init; }

    /// <summary>
    /// Whether the OpenAI-compatible server accepts <c>response_format: json_schema</c>. Off: the schema is described in
    /// the prompt and the reply goes through the usual parser and repair call.
    /// </summary>
    public bool OpenAiSupportsJsonSchema { get; init; } = true;

    /// <summary>Replay scenario name, looked up as <c>scenarios/&lt;name&gt;</c> next to the app.</summary>
    public string ReplayScenario { get; init; } = "wallpaper-replay";

    /// <summary>Optional explicit replay scenario folder (overrides <see cref="ReplayScenario"/>).</summary>
    public string? ReplayFolder { get; init; }

    /// <summary>
    /// Per-destination consent to send screenshots off the device, keyed by <c>Pet.Privacy.ConsentPolicy.Key</c>
    /// (<c>CloudConsent.Anthropic = true</c>). Asked before the first session with a cloud provider and again when the
    /// provider or its endpoint changes; local providers need none.
    /// </summary>
    public IReadOnlyDictionary<string, bool> CloudConsent { get; init; } = new Dictionary<string, bool>();

    /// <summary>True once the first-run consent window has been answered (accepted or declined).</summary>
    public bool FirstRunDone { get; init; }

    /// <summary>Opt-in: blur the contents of edit boxes (except the one the current "type" step points at) before upload.</summary>
    public bool RedactEditControls { get; init; }

    /// <summary>Opt-in: blur text that local OCR reads as an e-mail address, phone number or card number before upload.</summary>
    public bool RedactPiiText { get; init; }

    /// <summary>
    /// Hide the pet's windows from screenshots and screen recordings (<c>WDA_EXCLUDEFROMCAPTURE</c>). Off by default so the
    /// pet can be shown in demos; frames sent to a model never rely on it (the pet's windows are blacked out of them).
    /// </summary>
    public bool HidePetFromCapture { get; init; }

    /// <summary>Global hotkeys.</summary>
    public HotkeySettings Hotkeys { get; init; } = new();

    /// <summary>Pet-performed actions (M7): off by default, every action approved in a card.</summary>
    public ActionsSettings Actions { get; init; } = new();

    /// <summary>
    /// The character: <c>Placeholder</c> (the built-in vector figure) or the name of a folder under
    /// <c>&lt;app&gt;\assets\sprites\</c>. A pack that cannot be loaded falls back to the placeholder with a notice.
    /// </summary>
    public string SpritePack { get; init; } = "musume";

    /// <summary>
    /// Opt-in idle chatter: now and then a short line while the pet rests with no session (at most one every 20 minutes,
    /// never while a task runs). Off by default.
    /// </summary>
    public bool IdleChatter { get; init; }

    /// <summary>Pet size.</summary>
    [JsonConverter(typeof(JsonStringEnumConverter<PetSize>))]
    public PetSize PetSize { get; init; } = PetSize.Medium;

    /// <summary>How fast the pet travels to a target.</summary>
    [JsonConverter(typeof(JsonStringEnumConverter<MovementSpeed>))]
    public MovementSpeed MovementSpeed { get; init; } = MovementSpeed.Normal;

    /// <summary>Which side of a target the pet prefers to stand on.</summary>
    [JsonConverter(typeof(JsonStringEnumConverter<PointerSide>))]
    public PointerSide PointerSide { get; init; } = PointerSide.Auto;

    /// <summary>Whether the pet and its bubble stay above other windows.</summary>
    public bool AlwaysOnTop { get; init; } = true;

    /// <summary>Whether the debug overlay draws the last scan's elements.</summary>
    public bool ShowDebugOverlay { get; init; } = true;

    /// <summary>The scope a new task starts with.</summary>
    [JsonConverter(typeof(JsonStringEnumConverter<DefaultScope>))]
    public DefaultScope DefaultScope { get; init; } = DefaultScope.Screen;

    /// <summary>UI Automation depth and element caps (advanced).</summary>
    public ScanSettings Scan { get; init; } = new();

    /// <summary>Long edge in pixels of the screenshot sent to a model (at most 1568, plan section 5.5).</summary>
    public int ImageLongEdge { get; init; } = 1568;

    /// <summary>
    /// The colour theme: a name from <c>Pet.Common.Themes.ThemeRegistry</c> (built-in, the user's, or "&lt;pack&gt; (pack)").
    /// One that cannot be loaded falls back to <c>musume</c> with a notice.
    /// </summary>
    public string Theme { get; init; } = "musume";

    /// <summary>When true, the theme follows the Windows app mode: <c>musume</c> when light, <c>musume-dark</c> when dark.</summary>
    public bool ThemeFollowsSystem { get; init; }

    /// <summary>Per-character options keyed by pack name (blink rate, reactions, idle chatter …); unset ones come from the pack.</summary>
    public IReadOnlyDictionary<string, PackOptions> PackOptions { get; init; } = new Dictionary<string, PackOptions>();

    /// <summary>The options the user set for <paramref name="pack"/> (any case), or null.</summary>
    public PackOptions? OptionsFor(string pack) =>
        PackOptions.TryGetValue(pack, out var exact) ? exact
        : PackOptions.FirstOrDefault(p => p.Key.Equals(pack, StringComparison.OrdinalIgnoreCase)).Value;

    /// <summary>These settings with <paramref name="options"/> stored for <paramref name="pack"/> (removed when empty).</summary>
    public PetSettings WithOptionsFor(string pack, PackOptions options)
    {
        var all = PackOptions.Where(p => !p.Key.Equals(pack, StringComparison.OrdinalIgnoreCase)).ToDictionary(p => p.Key, p => p.Value);
        if (!options.IsEmpty)
        {
            all[pack] = options;
        }

        return this with { PackOptions = all };
    }
}

/// <summary>Global hotkey chords (<see cref="KeyChord"/> text such as <c>Ctrl+Alt+P</c>; empty means none).</summary>
public sealed record HotkeySettings
{
    /// <summary>Show or hide the pet and focus the input.</summary>
    public string ShowHide { get; init; } = "Ctrl+Alt+P";

    /// <summary>Pause or resume the session.</summary>
    public string PauseResume { get; init; } = "Ctrl+Alt+Space";

    /// <summary>Stop the session.</summary>
    public string Stop { get; init; } = "Ctrl+Alt+Escape";

    /// <summary>One debug scan (none by default).</summary>
    public string Scan { get; init; } = string.Empty;
}

/// <summary>Caps of the tiered UI Automation scan (plan section 4.2), as the user can tune them.</summary>
public sealed record ScanSettings
{
    /// <summary>Tree depth for the foreground window and recently appeared windows.</summary>
    public int DeepDepth { get; init; } = 12;

    /// <summary>Kept-element cap for a deep walk.</summary>
    public int DeepElementCap { get; init; } = 400;

    /// <summary>Tree depth for every other window.</summary>
    public int ShallowDepth { get; init; } = 3;

    /// <summary>Kept-element cap for a shallow walk.</summary>
    public int ShallowElementCap { get; init; } = 80;
}

/// <summary>Pet size (S / M / L).</summary>
public enum PetSize
{
    /// <summary>96 DIPs.</summary>
    Small,

    /// <summary>128 DIPs.</summary>
    Medium,

    /// <summary>176 DIPs.</summary>
    Large,
}

/// <summary>Travel speed of the pet.</summary>
public enum MovementSpeed
{
    /// <summary>Slower glides.</summary>
    Slow,

    /// <summary>The plan's 400–700 ms glides.</summary>
    Normal,

    /// <summary>Quicker glides.</summary>
    Fast,
}

/// <summary>Which side of a target the pet prefers.</summary>
public enum PointerSide
{
    /// <summary>Whichever side the placement solver scores best.</summary>
    Auto,

    /// <summary>Prefer standing left of the target.</summary>
    Left,

    /// <summary>Prefer standing right of the target.</summary>
    Right,
}

/// <summary>The scope a new task starts with.</summary>
public enum DefaultScope
{
    /// <summary>The whole screen.</summary>
    Screen,

    /// <summary>Ask (Screen / Pick window / Draw region) before every task.</summary>
    AskEveryTime,
}

/// <summary>Size and speed numbers behind the pet settings (one place, used by the shell).</summary>
public static class PetMetrics
{
    /// <summary>Pet window edge in DIPs for <paramref name="size"/>.</summary>
    public static double EdgeDips(PetSize size) => size switch
    {
        PetSize.Small => 96,
        PetSize.Large => 176,
        _ => 128,
    };

    /// <summary>
    /// The placement solver's side bias for <paramref name="side"/>: the preferred side (and its diagonals) scores 6 more,
    /// enough to win a near tie but less than a readable bubble (8) or not covering text (up to 12). Null for Auto.
    /// </summary>
    public static Func<PlacementSide, double>? SideBias(PointerSide side) => side switch
    {
        PointerSide.Left => s => s is PlacementSide.Left or PlacementSide.BelowLeft or PlacementSide.AboveLeft ? 6 : 0,
        PointerSide.Right => s => s is PlacementSide.Right or PlacementSide.BelowRight or PlacementSide.AboveRight ? 6 : 0,
        _ => null,
    };

    /// <summary>Glide duration multiplier for <paramref name="speed"/>.</summary>
    public static double DurationFactor(MovementSpeed speed) => speed switch
    {
        MovementSpeed.Slow => 1.6,
        MovementSpeed.Fast => 0.6,
        _ => 1.0,
    };
}
