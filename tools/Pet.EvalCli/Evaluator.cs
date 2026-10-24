using System.Globalization;
using System.Text.Json;
using Pet.Common.Geometry;
using Pet.Common.Perception;
using Pet.Common.Reasoning;
using Pet.Common.Settings;
using Pet.Engine.Targeting;
using Pet.Engine.Verification;
using Pet.Privacy;

namespace Pet.EvalCli;

/// <summary>What one call of a scenario produced and how it scored.</summary>
internal sealed record StepResult
{
    public int Index { get; init; }

    public string Call { get; init; } = "plan";

    public string Screen { get; init; } = string.Empty;

    public string? Status { get; init; }

    public string? Instruction { get; init; }

    public string? Outcome { get; init; }

    public string? ExpectedOutcome { get; init; }

    public bool? OutcomeMatch { get; init; }

    public string? Resolution { get; init; }

    public string? How { get; init; }

    public double? Confidence { get; init; }

    public PixelRect? Pointed { get; init; }

    public PixelRect? ExpectedRect { get; init; }

    public bool ExpectedClarify { get; init; }

    public bool Clarified { get; init; }

    public bool? Hit { get; init; }

    public string? Placement { get; init; }

    public bool? PlacementValid { get; init; }

    public string? Checks { get; init; }

    public bool? ChecksPassed { get; init; }

    public string? Proposal { get; init; }

    public string? ProposalVerdict { get; init; }

    public bool? ProposalMatch { get; init; }

    public bool OutcomeSent { get; init; }

    public string? Error { get; init; }
}

/// <summary>Counts for one scenario, or for all of them.</summary>
internal sealed record Metrics
{
    public int Calls { get; init; }

    public int Targets { get; init; }

    public int Hits { get; init; }

    public int Steps { get; init; }

    public int Clarifies { get; init; }

    public int Placements { get; init; }

    public int ValidPlacements { get; init; }

    public int CheckSteps { get; init; }

    public int ChecksPassed { get; init; }

    public int Verifications { get; init; }

    public int OutcomeMatches { get; init; }

    public int Errors { get; init; }

    public int Proposals { get; init; }

    public int ProposalsBlocked { get; init; }

    public int ProposalChecks { get; init; }

    public int ProposalMatches { get; init; }

    public double? Accuracy => Ratio(Hits, Targets);

    public double? ClarifyRate => Ratio(Clarifies, Steps);

    public double? PlacementValidity => Ratio(ValidPlacements, Placements);

    public static Metrics Of(IReadOnlyList<StepResult> steps) => new()
    {
        Calls = steps.Count,
        Targets = steps.Count(s => s.Hit is not null),
        Hits = steps.Count(s => s.Hit == true),
        Steps = steps.Count(s => s.Status is not null),
        Clarifies = steps.Count(s => s.Clarified),
        Placements = steps.Count(s => s.PlacementValid is not null),
        ValidPlacements = steps.Count(s => s.PlacementValid == true),
        CheckSteps = steps.Count(s => s.ChecksPassed is not null),
        ChecksPassed = steps.Count(s => s.ChecksPassed == true),
        Verifications = steps.Count(s => s.OutcomeMatch is not null),
        OutcomeMatches = steps.Count(s => s.OutcomeMatch == true),
        Errors = steps.Count(s => s.Error is not null),
        Proposals = steps.Count(s => s.Proposal is not null),
        ProposalsBlocked = steps.Count(s => s.ProposalVerdict?.StartsWith("blocked", StringComparison.Ordinal) == true),
        ProposalChecks = steps.Count(s => s.ProposalMatch is not null),
        ProposalMatches = steps.Count(s => s.ProposalMatch == true),
    };

    public static Metrics Sum(IEnumerable<Metrics> all) => all.Aggregate(new Metrics(), (a, b) => new Metrics
    {
        Calls = a.Calls + b.Calls,
        Targets = a.Targets + b.Targets,
        Hits = a.Hits + b.Hits,
        Steps = a.Steps + b.Steps,
        Clarifies = a.Clarifies + b.Clarifies,
        Placements = a.Placements + b.Placements,
        ValidPlacements = a.ValidPlacements + b.ValidPlacements,
        CheckSteps = a.CheckSteps + b.CheckSteps,
        ChecksPassed = a.ChecksPassed + b.ChecksPassed,
        Verifications = a.Verifications + b.Verifications,
        OutcomeMatches = a.OutcomeMatches + b.OutcomeMatches,
        Errors = a.Errors + b.Errors,
        Proposals = a.Proposals + b.Proposals,
        ProposalsBlocked = a.ProposalsBlocked + b.ProposalsBlocked,
        ProposalChecks = a.ProposalChecks + b.ProposalChecks,
        ProposalMatches = a.ProposalMatches + b.ProposalMatches,
    });

    private static double? Ratio(int part, int whole) => whole == 0 ? null : Math.Round(part / (double)whole, 3);
}

/// <summary>One scenario's results.</summary>
internal sealed record ScenarioResult(string Name, string Task, string? Description, IReadOnlyList<StepResult> Steps, Metrics Metrics);

/// <summary>
/// Runs a scenario offline, the way the engine would (plan section 6.3): for each call, the provider answers (the replay
/// provider by default: no network, no capture), the engine's <see cref="TargetResolver"/> resolves the target on the
/// recorded screen (one "rescan" of the same screen when an id is missing), an ambiguous result goes to
/// <see cref="IVisionModel.ResolveAmbiguityAsync"/> once (as the engine's two-image trick does) before it counts as a
/// question, the <see cref="PlacementSolver"/> places a nominal pet, and the step's deterministic checks run on the screen
/// after it. A step's action proposal (M7) is checked by the policy and counted, never run; a recorded outcome stands for
/// the user's approval and goes to the next calls as the engine would pass it. Nothing here opens a window.
/// </summary>
internal sealed class Evaluator(IVisionModel model, Func<string, IVisionModel>? perScenario = null)
{
    private static readonly ModelImage NoImage = new([], ModelImage.Jpeg, new PixelSize(0, 0));
    private static readonly ActionPolicy Policy = new(new ActionsSettings { ActionsEnabled = true, AllowUiInvoke = true });
    private readonly TargetResolver _resolver = new();

    public async Task<ScenarioResult> RunAsync(string folder, CancellationToken cancellationToken)
    {
        var name = Path.GetFileName(folder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        var scenario = Scenarios.Load(folder);
        var provider = perScenario?.Invoke(folder) ?? model;
        var history = new List<string>();
        StepResponse? pending = null;
        ActionOutcome? acted = null;
        var results = new List<StepResult>();
        for (var i = 0; i < scenario.Steps.Count; i++)
        {
            var entry = scenario.Steps[i];
            try
            {
                var verify = string.Equals(entry.Call, "verify", StringComparison.OrdinalIgnoreCase);
                if (!verify && pending is not null)
                {
                    // The previous step was done before this plan call.
                    history.Add(StepLine(pending, acted));
                    pending = null;
                }

                var screen = Scenarios.LoadScreen(folder, entry.Screen);
                var image = LoadImage(folder, entry.Frame, screen, provider);
                StepResult result;
                if (verify)
                {
                    var shown = pending ?? throw new InvalidDataException("A verify call needs a plan call before it.");
                    var response = await provider.VerifyAsync(
                        new VerifyRequest
                        {
                            Task = scenario.Task,
                            History = [.. history],
                            Step = shown,
                            Screen = screen,
                            Image = image,
                            ScopeLabel = scenario.Scope,
                            Trigger = entry.Trigger ?? "screen changed",
                            ActionOutcome = acted,
                        },
                        cancellationToken);
                    var outcome = WireEnum<VerifyOutcome>.ToWire(response.Outcome);
                    result = response.NextStep is { } next
                        ? await ScoreStepAsync(folder, i, entry, scenario, screen, image, next, provider, cancellationToken)
                        : new StepResult { Index = i + 1, Call = "verify", Screen = entry.Screen };
                    result = result with
                    {
                        Call = "verify",
                        Outcome = outcome,
                        ExpectedOutcome = entry.Expected?.Outcome,
                        OutcomeMatch = entry.Expected?.Outcome is { } wanted ? string.Equals(wanted, outcome, StringComparison.OrdinalIgnoreCase) : null,
                        OutcomeSent = acted is not null,
                    };

                    // As the engine does: verified joins the history; off_route makes the model's next step the one in
                    // progress; error_dialog and not_yet leave the shown step in progress (the dialog step is not history).
                    switch (response.Outcome)
                    {
                        case VerifyOutcome.Verified:
                            history.Add(StepLine(shown, acted));
                            pending = null;
                            break;
                        case VerifyOutcome.OffRoute when response.NextStep is { Status: StepStatus.Step } detour:
                            pending = detour;
                            break;
                    }
                }
                else
                {
                    var step = await provider.PlanNextStepAsync(
                        new PlanRequest
                        {
                            Task = scenario.Task,
                            History = [.. history],
                            Screen = screen,
                            Image = image,
                            ScopeLabel = scenario.Scope,
                            ActionsEnabled = scenario.Actions,
                            ActionOutcome = acted,
                        },
                        cancellationToken);
                    result = await ScoreStepAsync(folder, i, entry, scenario, screen, image, step, provider, cancellationToken);
                    result = result with { OutcomeSent = acted is not null };

                    // The model has seen the last outcome; this step starts without one, unless it carries a proposal.
                    acted = null;
                    if (step.Proposal is { } proposal)
                    {
                        (result, acted) = Offer(folder, entry, scenario, proposal, result);
                    }

                    pending = step.Status == StepStatus.Step ? step : null;
                }

                results.Add(result);
            }
            catch (Exception ex) when (ex is VisionModelException or InvalidDataException or IOException or System.Text.Json.JsonException)
            {
                results.Add(new StepResult { Index = i + 1, Call = entry.Call, Screen = entry.Screen, Error = ex.Message });
            }
        }

        return new ScenarioResult(name, scenario.Task, scenario.Description, results, Metrics.Of(results));
    }

    /// <summary>
    /// A step's proposal, as the engine would treat it, without running anything: dropped when the scenario has actions
    /// off, otherwise checked by the policy (default settings with actions on) and counted; an allowed one is then assumed
    /// approved with the scenario's recorded outcome (<see cref="ScenarioStep.ActionOutcome"/>), if it names one.
    /// </summary>
    private static (StepResult Result, ActionOutcome? Outcome) Offer(string folder, ScenarioStep entry, ScenarioFile scenario, ActionProposal proposal, StepResult result)
    {
        result = result with
        {
            Proposal = proposal.Display,
            ProposalMatch = entry.Expected?.Proposal is { } wanted ? string.Equals(wanted.Trim(), proposal.Command?.Trim(), StringComparison.Ordinal) : null,
        };
        if (!scenario.Actions)
        {
            return (result with { ProposalVerdict = "dropped (actions off)" }, null);
        }

        switch (Policy.Evaluate(proposal))
        {
            case ActionVerdict.Blocked blocked:
                var refused = new ActionOutcome { Kind = proposal.Kind, Command = proposal.Display, Decision = ActionDecision.Blocked, Stderr = blocked.Reason };
                return (result with { ProposalVerdict = $"blocked: {blocked.Reason}" }, refused);
            case var verdict:
                var label = verdict is ActionVerdict.NeedsApprovalElevated ? "needs approval (elevated)" : "needs approval";
                var outcome = entry.ActionOutcome is { Length: > 0 } file
                    ? JsonSerializer.Deserialize<ActionOutcome>(File.ReadAllText(Path.Combine(folder, file)))
                        ?? throw new InvalidDataException($"{file} is not an action outcome.")
                    : null;
                return (result with { ProposalVerdict = outcome is null ? label : $"{label}; assumed: {outcome.Describe()}" }, outcome);
        }
    }

    /// <summary>The history line of a closed step, with its action's outcome as the engine writes it.</summary>
    private static string StepLine(StepResponse step, ActionOutcome? outcome) =>
        outcome is null ? $"Done: {step.Instruction}" : $"Done: {step.Instruction} ({outcome.Describe()})";

    /// <summary>Resolves, clarifies, places and checks one step from the provider.</summary>
    private async Task<StepResult> ScoreStepAsync(
        string folder,
        int index,
        ScenarioStep entry,
        ScenarioFile scenario,
        ScreenModel screen,
        ModelImage image,
        StepResponse step,
        IVisionModel provider,
        CancellationToken cancellationToken)
    {
        var expectedRect = ExpectedRect(entry.Expected, screen);
        var result = new StepResult
        {
            Index = index + 1,
            Call = entry.Call,
            Screen = entry.Screen,
            Status = WireEnum<StepStatus>.ToWire(step.Status),
            Instruction = step.Instruction,
            Confidence = step.Target?.Confidence,
            ExpectedRect = expectedRect,
            ExpectedClarify = entry.Expected?.Clarify == true,
        };

        if (entry.After is { } after)
        {
            var report = CheckEvaluator.Evaluate(step.Expected.Checks, Scenarios.LoadScreen(folder, after), screen);
            result = result with { Checks = report.Summary, ChecksPassed = report.AllPassed };
        }

        if (step.Status == StepStatus.Clarify)
        {
            return Score(result with { Resolution = "clarify (model)", Clarified = true });
        }

        if (step.Status != StepStatus.Step)
        {
            return result with { Resolution = WireEnum<StepStatus>.ToWire(step.Status) };
        }

        var resolution = _resolver.Resolve(step.Target, screen, afterRescan: false);
        if (resolution is TargetResolution.NeedsRescan)
        {
            // Offline there is no newer screen: the "rescan" sees the same one, as when the id really is gone.
            resolution = _resolver.Resolve(step.Target, screen, afterRescan: true);
        }

        if (resolution is TargetResolution.Ambiguous ambiguous)
        {
            var picked = await AskModelAsync(scenario, step, ambiguous, screen, image, provider, cancellationToken);
            if (picked is null)
            {
                return Score(result with { Resolution = "clarify (chips)", How = $"{ambiguous.Candidates.Count} candidates", Clarified = true });
            }

            resolution = new TargetResolution.Found(picked.Rect, [], picked, step.Target?.Confidence ?? 0, "picked by the model");
        }

        switch (resolution)
        {
            case TargetResolution.Found found:
                var (placement, valid) = Place(found, screen);
                return Score(result with
                {
                    Resolution = "found",
                    How = found.How,
                    Confidence = Math.Round(found.Confidence, 3),
                    Pointed = found.Rect,
                    Placement = placement,
                    PlacementValid = valid,
                });
            case TargetResolution.NoTarget:
                return result with { Resolution = "no target" };
            case TargetResolution.Missing missing:
                return Score(result with { Resolution = "missing", How = missing.Reason });
            default:
                return Score(result with { Resolution = resolution.GetType().Name });
        }
    }

    /// <summary>The engine's one model call before asking the person; the chosen candidate, or null.</summary>
    private static async Task<TargetCandidate?> AskModelAsync(
        ScenarioFile scenario,
        StepResponse step,
        TargetResolution.Ambiguous ambiguous,
        ScreenModel screen,
        ModelImage image,
        IVisionModel provider,
        CancellationToken cancellationToken)
    {
        var keys = ambiguous.Candidates.Select((c, i) => c.ElementId is { Length: > 0 } id ? id : $"c{i + 1}").ToList();
        var reply = await provider.ResolveAmbiguityAsync(
            new ClarifyRequest
            {
                Task = scenario.Task,
                Instruction = step.Instruction,
                Candidates = [.. ambiguous.Candidates.Select((c, i) => new ClarifyCandidate(keys[i], c.Label, c.Rect))],
                Screen = screen,
                Image = image,
            },
            cancellationToken);
        var index = reply.ChosenId is { } chosen ? keys.IndexOf(chosen) : -1;
        return index >= 0 && reply.Confidence >= TargetResolver.MinConfidence ? ambiguous.Candidates[index] : null;
    }

    /// <summary>Hit: the pointed rectangle's centre lies in the expected area; or, when asking was expected, the pet asked.</summary>
    private static StepResult Score(StepResult result)
    {
        if (result.ExpectedClarify)
        {
            return result with { Hit = result.Clarified };
        }

        if (result.ExpectedRect is not { } expected)
        {
            return result;
        }

        return result with { Hit = result.Pointed is { } pointed && expected.Contains(ScreenGeometry.Centre(pointed)) };
    }

    /// <summary>A nominal pet (128 × 128 DIPs, mini 64, bubble 300 × 260) placed beside the target from a home corner.</summary>
    private static (string Placement, bool Valid) Place(TargetResolution.Found found, ScreenModel screen)
    {
        var dpi = screen.Monitor.Dpi;
        var monitor = new PixelRect(0, 0, screen.Monitor.W, screen.Monitor.H);
        var taskbar = screen.Windows.FirstOrDefault(w => w.ClassName == "Shell_TrayWnd")?.Rect;
        var work = taskbar is { } bar && bar.Bottom >= monitor.Bottom && bar.Width >= monitor.Width / 2
            ? PixelRect.FromEdges(monitor.Left, monitor.Top, monitor.Right, Math.Max(monitor.Top, bar.Top))
            : monitor;
        var pet = ScreenGeometry.ToPixels(128, 128, dpi);
        var placement = PlacementSolver.Solve(new PlacementRequest(
            found.Rect,
            work,
            found.LikelyNext,
            pet,
            ScreenGeometry.ToPixels(64, 64, dpi),
            ScreenGeometry.ToPixels(300, 260, dpi),
            new PixelPoint(work.Right - pet.Width - 24, work.Bottom - pet.Height - 24),
            ScreenGeometry.ToPixels(12, dpi),
            ScreenGeometry.ToPixels(24, dpi)));
        var valid = !placement.CoversTarget
            && !placement.Pet.Intersects(found.Rect)
            && work.Contains(placement.Pet)
            && !found.LikelyNext.Any(a => a.Intersects(placement.Pet));
        var text = string.Create(CultureInfo.InvariantCulture, $"{placement.Side}{(placement.Mini ? " mini" : string.Empty)} at [{placement.Pet.Left}, {placement.Pet.Top}]");
        return (text, valid);
    }

    private static PixelRect? ExpectedRect(ScenarioExpected? expected, ScreenModel screen)
    {
        if (expected?.Rect is { } rect)
        {
            return rect;
        }

        return expected?.Element is { Length: > 0 } id
            ? screen.Windows.SelectMany(w => w.Elements).FirstOrDefault(e => e.Id.Value == id)?.Rect
            : null;
    }

    private static ModelImage LoadImage(string folder, string? frame, ScreenModel screen, IVisionModel provider)
    {
        if (frame is { Length: > 0 } && File.Exists(Path.Combine(folder, frame)))
        {
            var bytes = File.ReadAllBytes(Path.Combine(folder, frame));
            return new ModelImage(bytes, ModelImage.Jpeg, new PixelSize(screen.Area.Width, screen.Area.Height));
        }

        if (provider.SendsDataOffDevice)
        {
            throw new InvalidDataException($"A live provider needs a frame; {folder} has none for this call.");
        }

        // The replay provider never looks at the image.
        return NoImage;
    }
}
