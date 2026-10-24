using Pet.Common.Perception;
using Pet.Common.Reasoning;

namespace Pet.Engine.Verification;

/// <summary>What one deterministic check concluded.</summary>
public enum CheckOutcome
{
    /// <summary>The screen shows what the check asks for.</summary>
    Pass,

    /// <summary>The screen contradicts the check.</summary>
    Fail,

    /// <summary>The check cannot be decided from the screen model (unsupported type, missing field, unknown state).</summary>
    Unknown,
}

/// <summary>One check and its outcome.</summary>
/// <param name="Check">The check from <c>expected.checks</c>.</param>
/// <param name="Outcome">Pass, fail or unknown.</param>
/// <param name="Detail">What was found, for the session transcript and PlanCli.</param>
public sealed record CheckResult(ExpectedCheck Check, CheckOutcome Outcome, string Detail);

/// <summary>All check results of one evaluation.</summary>
/// <param name="Results">One result per check, in order.</param>
public sealed record CheckReport(IReadOnlyList<CheckResult> Results)
{
    /// <summary>True when there is at least one check and every check passed: the step is verified without a model call.</summary>
    public bool AllPassed => Results.Count > 0 && Results.All(r => r.Outcome == CheckOutcome.Pass);

    /// <summary>"2 pass, 1 unknown" for logs.</summary>
    public string Summary => Results.Count == 0
        ? "no checks"
        : string.Join(", ", Results.GroupBy(r => r.Outcome).Select(g => $"{g.Count()} {g.Key.ToString().ToLowerInvariant()}"));
}

/// <summary>
/// Evaluates a step's <c>expected.checks</c> against a <see cref="ScreenModel"/> (plan section 5.3 item 1). Pure: no
/// capture, no model, no clock. Element checks look in the foreground window first, then the other windows by z-order,
/// and ignore elements UI Automation reports as offscreen. Names match case-insensitively, exactly or (for names of four
/// or more characters) as a substring; <c>element_gone</c> uses exact names only, so "Save" is not kept alive by
/// "Save as". <c>text_present</c> passes when the text appears in a line read by local OCR (on whole words) or in a
/// visible element's name; it fails only when OCR ran and found nothing, and is unknown without OCR. The rule table below
/// is the one place that knows the check types.
/// </summary>
public static class CheckEvaluator
{
    private const int MinSubstringLength = 4;

    private static readonly Dictionary<string, Func<ExpectedCheck, Context, CheckResult>> Rules = new(StringComparer.Ordinal)
    {
        ["element_exists"] = ElementExists,
        ["element_gone"] = ElementGone,
        ["element_toggled"] = ElementToggled,
        ["element_selected"] = ElementSelected,
        ["window_title_contains"] = WindowTitleContains,
        ["window_appeared"] = WindowAppeared,
        ["foreground_process"] = ForegroundProcess,
        ["value_equals"] = ValueEquals,
        ["text_present"] = TextPresent,
    };

    /// <summary>Evaluates <paramref name="checks"/> on <paramref name="screen"/>.</summary>
    /// <param name="checks">The step's expected checks.</param>
    /// <param name="screen">The screen now.</param>
    /// <param name="before">The screen the step was shown on (for <c>window_appeared</c>); null when unknown.</param>
    public static CheckReport Evaluate(IReadOnlyList<ExpectedCheck> checks, ScreenModel screen, ScreenModel? before = null)
    {
        var context = new Context(screen, before);
        return new CheckReport([.. checks.Select(check => Rules.TryGetValue(check.Type, out var rule)
            ? rule(check, context)
            : new CheckResult(check, CheckOutcome.Unknown, $"unsupported check type \"{check.Type}\""))]);
    }

    private static CheckResult ElementExists(ExpectedCheck check, Context context)
    {
        if (Blank(check.Name))
        {
            return Unknown(check, "no name given");
        }

        return context.Find(check.Name!, check.ControlType, exactOnly: false) is { } hit
            ? new CheckResult(check, CheckOutcome.Pass, $"found {Describe(hit)}")
            : new CheckResult(check, CheckOutcome.Fail, $"no visible {Wanted(check)}");
    }

    private static CheckResult ElementGone(ExpectedCheck check, Context context)
    {
        if (Blank(check.Name))
        {
            return Unknown(check, "no name given");
        }

        return context.Find(check.Name!, check.ControlType, exactOnly: true) is { } hit
            ? new CheckResult(check, CheckOutcome.Fail, $"still there: {Describe(hit)}")
            : new CheckResult(check, CheckOutcome.Pass, $"no visible {Wanted(check)}");
    }

    private static CheckResult ElementToggled(ExpectedCheck check, Context context)
    {
        if (Blank(check.Name))
        {
            return Unknown(check, "no name given");
        }

        var wanted = string.Equals(check.Text?.Trim(), "off", StringComparison.OrdinalIgnoreCase) ? "off" : "on";
        if (context.Find(check.Name!, check.ControlType, exactOnly: false) is not { } hit)
        {
            return new CheckResult(check, CheckOutcome.Fail, $"no visible {Wanted(check)}");
        }

        return hit.Element.ToggleState switch
        {
            null => Unknown(check, $"{Describe(hit)} has no toggle state"),
            var state when state == wanted => new CheckResult(check, CheckOutcome.Pass, $"{Describe(hit)} is {state}"),
            var state => new CheckResult(check, CheckOutcome.Fail, $"{Describe(hit)} is {state}, wanted {wanted}"),
        };
    }

    private static CheckResult ElementSelected(ExpectedCheck check, Context context)
    {
        if (Blank(check.Name))
        {
            return Unknown(check, "no name given");
        }

        if (context.Find(check.Name!, check.ControlType, exactOnly: false) is not { } hit)
        {
            return new CheckResult(check, CheckOutcome.Fail, $"no visible {Wanted(check)}");
        }

        return hit.Element.IsSelected switch
        {
            true => new CheckResult(check, CheckOutcome.Pass, $"{Describe(hit)} is selected"),
            false => new CheckResult(check, CheckOutcome.Fail, $"{Describe(hit)} is not selected"),
            null => Unknown(check, $"{Describe(hit)} has no selection state"),
        };
    }

    private static CheckResult WindowTitleContains(ExpectedCheck check, Context context)
    {
        if (Blank(check.Text))
        {
            return Unknown(check, "no text given");
        }

        if (context.Screen.Foreground is not { } foreground)
        {
            return Unknown(check, "no foreground window in scope");
        }

        return Contains(foreground.Title, check.Text!)
            ? new CheckResult(check, CheckOutcome.Pass, $"foreground \"{foreground.Title}\"")
            : new CheckResult(check, CheckOutcome.Fail, $"foreground is \"{foreground.Title}\"");
    }

    private static CheckResult WindowAppeared(ExpectedCheck check, Context context)
    {
        if (Blank(check.Text))
        {
            return Unknown(check, "no text given");
        }

        var text = check.Text!;
        var matches = context.Screen.Windows.Where(w => Contains(w.Title, text)).ToList();
        if (matches.Count == 0)
        {
            return new CheckResult(check, CheckOutcome.Fail, $"no window titled like \"{text.Trim()}\"");
        }

        if (context.Before is not { } before)
        {
            return new CheckResult(check, CheckOutcome.Pass, $"\"{matches[0].Title}\" is open (no earlier screen to compare)");
        }

        // New means: no window with this handle carried such a title before (a reused window that changed title counts).
        var appeared = matches.FirstOrDefault(w => !before.Windows.Any(b => b.Hwnd == w.Hwnd && Contains(b.Title, text)));
        return appeared is not null
            ? new CheckResult(check, CheckOutcome.Pass, $"\"{appeared.Title}\" appeared")
            : new CheckResult(check, CheckOutcome.Fail, $"\"{matches[0].Title}\" was already open");
    }

    private static CheckResult ForegroundProcess(ExpectedCheck check, Context context)
    {
        if (Blank(check.Text))
        {
            return Unknown(check, "no process given");
        }

        if (context.Screen.Foreground is not { } foreground)
        {
            return Unknown(check, "no foreground window in scope");
        }

        var wanted = check.Text!.Trim();
        if (wanted.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            wanted = wanted[..^4];
        }

        return string.Equals(foreground.Process, wanted, StringComparison.OrdinalIgnoreCase)
            ? new CheckResult(check, CheckOutcome.Pass, $"foreground process {foreground.Process}")
            : new CheckResult(check, CheckOutcome.Fail, $"foreground process is {foreground.Process}");
    }

    private static CheckResult ValueEquals(ExpectedCheck check, Context context)
    {
        if (Blank(check.Name) || check.Text is null)
        {
            return Unknown(check, "needs a name and a value");
        }

        if (context.Find(check.Name!, check.ControlType, exactOnly: false) is not { } hit)
        {
            return new CheckResult(check, CheckOutcome.Fail, $"no visible {Wanted(check)}");
        }

        // The value itself never goes into the detail: it stays on the device and out of transcripts.
        return hit.Element.Value switch
        {
            null => Unknown(check, $"{Describe(hit)} exposes no value"),
            var value when string.Equals(value.Trim(), check.Text.Trim(), StringComparison.OrdinalIgnoreCase) =>
                new CheckResult(check, CheckOutcome.Pass, $"{Describe(hit)} holds the expected value"),
            _ => new CheckResult(check, CheckOutcome.Fail, $"{Describe(hit)} holds a different value"),
        };
    }

    private static CheckResult TextPresent(ExpectedCheck check, Context context)
    {
        if (Blank(check.Text))
        {
            return Unknown(check, "no text given");
        }

        var text = check.Text!.Trim();
        if (context.Screen.Text?.Any(l => l.Find(text) is not null) == true)
        {
            // Not the rest of the line: what OCR reads stays out of transcripts.
            return new CheckResult(check, CheckOutcome.Pass, "read on screen by OCR");
        }

        if (context.Find(text, controlType: null, exactOnly: false) is { } hit)
        {
            return new CheckResult(check, CheckOutcome.Pass, $"found {Describe(hit)}");
        }

        return context.Screen.Text is null
            ? Unknown(check, "no OCR on this observation and no element shows it")
            : new CheckResult(check, CheckOutcome.Fail, $"\"{text}\" is not on screen");
    }

    private static CheckResult Unknown(ExpectedCheck check, string detail) => new(check, CheckOutcome.Unknown, detail);

    private static bool Blank(string? text) => string.IsNullOrWhiteSpace(text);

    private static bool Contains(string title, string text) => title.Contains(text.Trim(), StringComparison.OrdinalIgnoreCase);

    private static string Wanted(ExpectedCheck check) =>
        Blank(check.ControlType) ? $"\"{check.Name?.Trim()}\"" : $"{check.ControlType!.Trim()} \"{check.Name?.Trim()}\"";

    private static string Describe(Hit hit) => $"{hit.Element.Type} \"{hit.Element.Name}\" in {hit.Window.Id}";

    private sealed record Hit(WindowInfo Window, UiElementInfo Element);

    /// <summary>The screen with its windows in search order (foreground first, then z-order).</summary>
    private sealed class Context(ScreenModel screen, ScreenModel? before)
    {
        private readonly IReadOnlyList<WindowInfo> _ordered = [.. screen.Windows.OrderByDescending(w => w.IsForeground).ThenBy(w => w.Z)];

        public ScreenModel Screen { get; } = screen;

        public ScreenModel? Before { get; } = before;

        /// <summary>The first visible element named <paramref name="name"/> (exact matches before substring matches).</summary>
        public Hit? Find(string name, string? controlType, bool exactOnly)
        {
            var wanted = name.Trim();
            var type = NormalizeType(controlType);
            var candidates = _ordered
                .SelectMany(w => w.Elements.Where(e => !e.Offscreen && (type is null || string.Equals(e.Type, type, StringComparison.OrdinalIgnoreCase)))
                .Select(e => new Hit(w, e)))
                .ToList();
            var exact = candidates.FirstOrDefault(h => string.Equals(h.Element.Name.Trim(), wanted, StringComparison.OrdinalIgnoreCase));
            if (exact is not null || exactOnly || wanted.Length < MinSubstringLength)
            {
                return exact;
            }

            return candidates.FirstOrDefault(h => h.Element.Name.Contains(wanted, StringComparison.OrdinalIgnoreCase));
        }

        private static string? NormalizeType(string? controlType)
        {
            if (string.IsNullOrWhiteSpace(controlType))
            {
                return null;
            }

            var type = controlType.Trim();
            return type.StartsWith("ControlType.", StringComparison.OrdinalIgnoreCase) ? type["ControlType.".Length..] : type;
        }
    }
}
