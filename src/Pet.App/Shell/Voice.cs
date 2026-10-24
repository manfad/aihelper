namespace Pet.App.Shell;

/// <summary>
/// The pet's own lines (English), in one table: short, warm, and only ever said in answer to something that happened
/// (an engine event, the user's own pause, launch, quit). The model's words are never replaced: a preface goes in front
/// of them. <see cref="Pick"/> chooses at random without repeating the line said last from the same list.
/// </summary>
internal sealed class Voice
{
    /// <summary>On launch.</summary>
    public static readonly IReadOnlyList<string> Greeting = ["Hi! Tell me what you want to do and I'll point the way."];

    /// <summary>In front of a new step's instruction.</summary>
    public static readonly IReadOnlyList<string> StepReady = ["Next:", "Okay —", "Here:"];

    /// <summary>A step was verified (the model's own remark, if any, follows).</summary>
    public static readonly IReadOnlyList<string> Verified = ["Nice.", "Got it.", "That's the one."];

    /// <summary>The user went another way (the model's explanation follows).</summary>
    public static readonly IReadOnlyList<string> OffRoute = ["Different route, that's fine — from here…"];

    /// <summary>A dialog came up (the model's explanation follows).</summary>
    public static readonly IReadOnlyList<string> Dialog = ["Something popped up —", "One thing first —"];

    /// <summary>In front of why the pet is stuck.</summary>
    public static readonly IReadOnlyList<string> Confused = ["Hmm.", "Hmm, I'm not sure.", "Hmm, that's odd."];

    /// <summary>Nothing happened for a while (instead of the engine's own nudge).</summary>
    public static readonly IReadOnlyList<string> Nudge =
    [
        "Still with me? The highlighted spot is next — or tell me if something looks different.",
        "No rush. The ring shows what to click next.",
        "Whenever you're ready: the highlighted control is next.",
    ];

    /// <summary>An action the pet ran failed, timed out or was stopped (the card shows the exit code).</summary>
    public static readonly IReadOnlyList<string> ActionFailed = ["Hmm, that didn't work.", "That didn't go as planned."];

    /// <summary>The user paused.</summary>
    public static readonly IReadOnlyList<string> Paused = ["I'll wait here. Press Resume when you're ready.", "Taking a break. Resume when you like."];

    /// <summary>The user resumed.</summary>
    public static readonly IReadOnlyList<string> Resumed = ["Back to it.", "Okay, where were we…"];

    /// <summary>The task is finished (the model's closing words, if any, follow).</summary>
    public static readonly IReadOnlyList<string> TaskComplete = ["All done!", "All done — nicely done!"];

    /// <summary>On quit.</summary>
    public static readonly IReadOnlyList<string> Goodbye = ["Bye for now!", "See you soon!"];

    /// <summary>Idle chatter (off by default; only at rest, at most one every 20 minutes).</summary>
    public static readonly IReadOnlyList<string> Idle =
    [
        "Need a hand with anything? Just click me.",
        "I'm here if you want me to show you something.",
        "Stuck on a setting? I can point the way.",
    ];

    private readonly Random _random;
    private readonly Dictionary<IReadOnlyList<string>, string> _last = new(ReferenceEqualityComparer.Instance);

    /// <summary>Creates a voice; <paramref name="random"/> picks the lines (a fresh generator when null).</summary>
    public Voice(Random? random = null) => _random = random ?? new Random();

    /// <summary>A line from <paramref name="lines"/>, never the one picked last from the same list (when there is a choice).</summary>
    public string Pick(IReadOnlyList<string> lines)
    {
        var choices = _last.TryGetValue(lines, out var last) && lines.Count > 1 ? lines.Where(l => l != last).ToList() : lines;
        var line = choices[_random.Next(choices.Count)];
        _last[lines] = line;
        return line;
    }

    /// <summary><paramref name="preface"/> followed by <paramref name="words"/> (the model's), or the preface alone when there are none.</summary>
    public static string Join(string preface, string? words) =>
        string.IsNullOrWhiteSpace(words) ? preface : $"{preface} {words.Trim()}";
}
