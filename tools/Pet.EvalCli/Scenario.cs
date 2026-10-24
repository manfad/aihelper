using System.Text.Json;
using System.Text.Json.Serialization;
using Pet.Common.Geometry;
using Pet.Common.Perception;

namespace Pet.EvalCli;

/// <summary>
/// <c>scenario.json</c>: one recorded (or hand-made) run of a task, step by step (plan section 6.3). Next to it live the
/// files it names: <c>screen-*.json</c> (screen models), optional <c>frame-*.jpg</c> (only synthetic or hand-made frames
/// are committed), and the replayed answers <c>step-N.json</c> / <c>verify-N.json</c> that
/// <see cref="Pet.Reasoning.Providers.ReplayVisionModel"/> reads by number.
/// </summary>
internal sealed record ScenarioFile
{
    /// <summary>The task as the user typed it.</summary>
    [JsonPropertyName("task")]
    public string Task { get; init; } = string.Empty;

    /// <summary>The scope label of the run ("Screen", "Window: Settings").</summary>
    [JsonPropertyName("scope")]
    public string Scope { get; init; } = "Screen";

    /// <summary>What the scenario exercises, for people.</summary>
    [JsonPropertyName("description")]
    public string? Description { get; init; }

    /// <summary>
    /// True when the run had actions turned on (M7): plan calls then say so, and a step's proposal is checked with the
    /// policy and counted. Nothing is ever executed by the eval.
    /// </summary>
    [JsonPropertyName("actions")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Actions { get; init; }

    /// <summary>The model calls of the run, in order.</summary>
    [JsonPropertyName("steps")]
    public IReadOnlyList<ScenarioStep> Steps { get; init; } = [];
}

/// <summary>One model call of a scenario and what should come of it.</summary>
internal sealed record ScenarioStep
{
    /// <summary><c>plan</c> (the next step is planned on <see cref="Screen"/>) or <c>verify</c> (the previous plan step is checked on it).</summary>
    [JsonPropertyName("call")]
    public string Call { get; init; } = "plan";

    /// <summary>The screen model the call sees (file name in the scenario folder).</summary>
    [JsonPropertyName("screen")]
    public string Screen { get; init; } = string.Empty;

    /// <summary>The screenshot the call sees, when the scenario has one (needed only for live providers).</summary>
    [JsonPropertyName("frame")]
    public string? Frame { get; init; }

    /// <summary>The recorded answer this call replays (documentation; the replay provider picks it by number).</summary>
    [JsonPropertyName("answer")]
    public string? Answer { get; init; }

    /// <summary>For plan calls: the screen after the user did the step, to run its deterministic checks on.</summary>
    [JsonPropertyName("after")]
    public string? After { get; init; }

    /// <summary>For verify calls: what made the pet look again.</summary>
    [JsonPropertyName("trigger")]
    public string? Trigger { get; init; }

    /// <summary>
    /// For plan calls whose step carries a proposal: a recorded <c>ActionOutcome</c> file (in the scenario folder) that
    /// stands for the user approving it and what it printed. The eval never runs the proposal; the next verify and plan
    /// calls get this outcome, as the engine would pass the real one.
    /// </summary>
    [JsonPropertyName("action_outcome")]
    public string? ActionOutcome { get; init; }

    /// <summary>What a good answer looks like.</summary>
    [JsonPropertyName("expected")]
    public ScenarioExpected? Expected { get; init; }
}

/// <summary>The expected outcome of one call: where the pet should point (or that it should ask), and a verify outcome.</summary>
internal sealed record ScenarioExpected
{
    /// <summary>The target's element id in the screen model (its rectangle is the expected area).</summary>
    [JsonPropertyName("element")]
    public string? Element { get; init; }

    /// <summary>The target's visible text (for people; the rectangle decides).</summary>
    [JsonPropertyName("text")]
    public string? Text { get; init; }

    /// <summary>The area the pointed rectangle's centre must fall in.</summary>
    [JsonPropertyName("rect")]
    public PixelRect? Rect { get; init; }

    /// <summary>True when the right behaviour is to ask (low confidence, a real ambiguity).</summary>
    [JsonPropertyName("clarify")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Clarify { get; init; }

    /// <summary>For verify calls: verified | off_route | not_yet | error_dialog.</summary>
    [JsonPropertyName("outcome")]
    public string? Outcome { get; init; }

    /// <summary>Where this expectation came from (for example "resolver, review me" for converted recordings).</summary>
    [JsonPropertyName("source")]
    public string? Source { get; init; }

    /// <summary>For plan calls: the exact command the step's proposal should carry (M7).</summary>
    [JsonPropertyName("proposal")]
    public string? Proposal { get; init; }
}

/// <summary>Reads scenarios and their screens.</summary>
internal static class Scenarios
{
    /// <summary>The file that marks a scenario folder.</summary>
    public const string FileName = "scenario.json";

    /// <summary>Options for scenario files (readable, nulls left out).</summary>
    public static JsonSerializerOptions Json { get; } = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>Every folder under <paramref name="root"/> with a scenario file, by name.</summary>
    public static IReadOnlyList<string> Find(string root) =>
        Directory.Exists(root)
            ? [.. Directory.EnumerateDirectories(root).Where(d => File.Exists(Path.Combine(d, FileName))).OrderBy(d => d, StringComparer.OrdinalIgnoreCase)]
            : [];

    /// <summary>Reads the scenario in <paramref name="folder"/>.</summary>
    public static ScenarioFile Load(string folder) =>
        JsonSerializer.Deserialize<ScenarioFile>(File.ReadAllText(Path.Combine(folder, FileName)), Json)
            ?? throw new InvalidDataException($"{Path.Combine(folder, FileName)} is empty.");

    /// <summary>Reads a screen model of the scenario.</summary>
    public static ScreenModel LoadScreen(string folder, string file) =>
        ScreenModelJson.Deserialize(File.ReadAllText(Path.Combine(folder, file)))
            ?? throw new InvalidDataException($"{file} is not a screen model.");

    /// <summary>
    /// The scenarios root: <c>tests/scenarios</c> found upward from the working directory (a checkout), else the copy
    /// next to the tool (<c>scenarios/</c>, JSON only).
    /// </summary>
    public static string DefaultRoot()
    {
        for (var dir = new DirectoryInfo(Directory.GetCurrentDirectory()); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "tests", "scenarios");
            if (Directory.Exists(candidate))
            {
                return candidate;
            }
        }

        return Path.Combine(AppContext.BaseDirectory, "scenarios");
    }
}
