using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Pet.Common.Geometry;
using Pet.Common.Perception;
using Pet.Common.Reasoning;
using Pet.Common.Settings;
using Pet.Engine.Targeting;
using Pet.Perception.Capture;
using Pet.Perception.Desktop;
using Pet.Perception.Pipeline;
using Pet.Perception.Uia;
using Pet.Privacy;
using Pet.Reasoning;

namespace Pet.PlanCli;

/// <summary>
/// The M2 end-to-end artifact: one observation through the capture gate (as a one-shot), one
/// <see cref="IVisionModel.PlanNextStepAsync"/>, the target resolver and the placement solver with a nominal pet size.
/// Writes <c>request.json</c> (text only), <c>response.json</c>, <c>resolved.json</c>, <c>model.json</c> and
/// <c>frame.jpg</c> (exactly what the model saw) to the output folder. It captures the screen and, with the Anthropic
/// provider, sends that frame to Anthropic, so only run it when you mean to. See docs/TESTING.md.
/// </summary>
internal static class Program
{
    private const string Usage =
        """
        Usage: Pet.PlanCli --task "<text>" [--provider Anthropic|Replay] [--scope screen|window:<title>|region:l,t,r,b]
                           [--out <folder>] [--delay <seconds>] [--history "<done step>"]...

          --task <text>       what to ask for, as you would type it in the bubble
          --provider <name>   overrides "Provider" from %LOCALAPPDATA%\aihelper\config.json (default there: Anthropic)
          --scope <scope>     screen (default) | window:<title substring> | region:l,t,r,b (physical pixels)
          --out <folder>      where the artifact goes (default frames\plan-<timestamp>; created if missing)
          --delay <seconds>   wait before reading the screen, e.g. to open a menu or move this terminal (Ctrl+C cancels)
          --history <line>    a completed step, repeatable (Replay uses the count to pick step-<N+1>.json)

        Anthropic reads ANTHROPIC_API_KEY. The exclusion list from config.json (or the defaults) is applied, and
        excluded windows are black in frame.jpg.
        """;

    private static readonly JsonSerializerOptions Json = new(StepJson.Options)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        if (!TryParse(args, out var options, out var error))
        {
            Console.Error.WriteLine(error);
            Console.Error.WriteLine(Usage);
            return 2;
        }

        var settings = new SettingsStore(SettingsStore.DefaultPath).Load();
        var model = VisionModelRegistry.Create(settings, options.Provider);
        if (model.SetupProblem is { } problem)
        {
            Console.Error.WriteLine(problem);
            return 1;
        }

        var gate = new CaptureGate();
        using var cancel = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            gate.CloseAll();
            cancel.Cancel();
        };

        try
        {
            if (options.Delay > TimeSpan.Zero)
            {
                Console.WriteLine($"Reading the screen in {options.Delay.TotalSeconds:0} s…");
                await Task.Delay(options.Delay, cancel.Token);
            }

            var scope = ResolveScope(options.Scope);
            using var scanner = new UiaScanner();
            var reader = new ScreenReader(new ScreenModelBuilder(scanner, tracker: null, scanner.Limits), new GdiScreenCapture());
            var exclusions = ExclusionList.From(settings.Exclusions);

            using var permit = gate.BeginOneShot(model.DestinationLabel());
            var (screen, image) = await ObserveAsync(reader, scope, exclusions, permit);
            var request = new PlanRequest
            {
                Task = options.Task,
                History = options.History,
                Screen = screen,
                Image = image,
                ScopeLabel = scope.Label,
                Locale = CultureInfo.CurrentUICulture.Name is { Length: > 0 } locale ? locale : "en-US",
            };

            Directory.CreateDirectory(options.Out);
            await File.WriteAllBytesAsync(Path.Combine(options.Out, "frame.jpg"), image.Bytes, cancel.Token);
            await File.WriteAllTextAsync(Path.Combine(options.Out, "model.json"), ScreenModelJson.Serialize(screen, indented: true), cancel.Token);
            await File.WriteAllTextAsync(Path.Combine(options.Out, "request.json"), RequestJson(model, request), cancel.Token);

            Console.WriteLine($"Asking {model.DestinationLabel()}…");
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var step = await model.PlanNextStepAsync(request, cancel.Token);
            var modelMs = clock.ElapsedMilliseconds;
            await File.WriteAllTextAsync(Path.Combine(options.Out, "response.json"), StepJson.Serialize(step), cancel.Token);

            var resolver = new TargetResolver();
            var resolution = step.Status == StepStatus.Step ? resolver.Resolve(step.Target, screen, afterRescan: false) : null;
            var rescanned = false;
            if (resolution is TargetResolution.NeedsRescan)
            {
                // Same rule as the engine: one more look, then fall back.
                (screen, _) = await ObserveAsync(reader, scope, exclusions, permit);
                resolution = resolver.Resolve(step.Target, screen, afterRescan: true);
                rescanned = true;
            }

            var placement = resolution is TargetResolution.Found found ? Place(found) : null;
            await File.WriteAllTextAsync(
                Path.Combine(options.Out, "resolved.json"),
                JsonSerializer.Serialize(Describe(step, resolution, rescanned, placement, modelMs), Json),
                cancel.Token);

            Console.WriteLine($"{WireEnum<StepStatus>.ToWire(step.Status)}: {step.Instruction}");
            Console.WriteLine($"Target: {Summary(resolution)}");
            if (placement is not null)
            {
                Console.WriteLine($"Pet: {placement.Side}{(placement.Mini ? " (mini)" : string.Empty)} at [{placement.Pet.Left}, {placement.Pet.Top}]");
            }

            Console.WriteLine($"Wrote request.json, response.json, resolved.json, model.json and frame.jpg to {Path.GetFullPath(options.Out)}");
            return 0;
        }
        catch (OperationCanceledException)
        {
            Console.Error.WriteLine("Cancelled.");
            return 1;
        }
        catch (VisionModelException ex)
        {
            Console.Error.WriteLine($"Model error ({ex.Error}): {ex.Message}");
            return 1;
        }
        catch (Exception ex) when (ex is TimeoutException or ScopeUnavailableException or InvalidOperationException or ArgumentException or IOException)
        {
            Console.Error.WriteLine($"Failed: {ex.Message}");
            return 1;
        }
    }

    private static async Task<(ScreenModel Screen, ModelImage Image)> ObserveAsync(
        ScreenReader reader, Scope scope, ExclusionList exclusions, CapturePermit permit)
    {
        using var observation = await reader.ReadAsync(scope, exclusions, permit);
        permit.ThrowIfRevoked();
        return (observation.Model, observation.Frame.EncodeForModel());
    }

    /// <summary>The solver with the app's nominal sizes: a 128-DIP pet starting bottom-right, a 300 × 260-DIP bubble.</summary>
    private static Placement Place(TargetResolution.Found found)
    {
        var monitor = TopLevelWindows.PrimaryMonitor();
        var dpi = monitor.Dpi;
        var pet = ScreenGeometry.ToPixels(128, 128, dpi);
        var start = ScreenGeometry.BottomRight(pet, monitor.WorkArea, ScreenGeometry.ToPixels(16, dpi));
        return PlacementSolver.Solve(new PlacementRequest(
            found.Rect,
            monitor.WorkArea,
            found.LikelyNext,
            pet,
            ScreenGeometry.ToPixels(64, 64, dpi),
            ScreenGeometry.ToPixels(300, 260, dpi),
            start,
            ScreenGeometry.ToPixels(12, dpi),
            ScreenGeometry.ToPixels(24, dpi)));
    }

    private static string RequestJson(IVisionModel model, PlanRequest request) => JsonSerializer.Serialize(
        new
        {
            provider = model.Name,
            destination = model.DestinationLabel(),
            task = request.Task,
            history = request.History,
            scope = request.ScopeLabel,
            locale = request.Locale,
            image = new { mediaType = request.Image.MediaType, width = request.Image.Size.Width, height = request.Image.Size.Height, bytes = request.Image.Bytes.Length },
            system = "docs/PROMPTS.md#prompt:system",
            text = new PromptBuilder().BuildPlanText(request),
        },
        Json);

    private static object Describe(StepResponse step, TargetResolution? resolution, bool rescanned, Placement? placement, long modelMs) => new
    {
        status = WireEnum<StepStatus>.ToWire(step.Status),
        modelMs,
        rescanned,
        resolution = resolution switch
        {
            TargetResolution.Found f => (object)new { kind = "found", rect = f.Rect, how = f.How, confidence = f.Confidence, match = f.Match, likelyNext = f.LikelyNext },
            TargetResolution.Ambiguous a => new { kind = "ambiguous", question = a.Question, candidates = a.Candidates },
            TargetResolution.Missing m => new { kind = "missing", reason = m.Reason },
            TargetResolution.NoTarget => new { kind = "none" },
            TargetResolution.NeedsRescan r => new { kind = "missing-after-rescan", elementId = r.ElementId },
            _ => new { kind = "not-a-step" },
        },
        placement,
    };

    private static string Summary(TargetResolution? resolution) => resolution switch
    {
        TargetResolution.Found f => $"{f.Match.Label} [{f.Rect.Left}, {f.Rect.Top}, {f.Rect.Right}, {f.Rect.Bottom}] ({f.How}, confidence {f.Confidence:0.00})",
        TargetResolution.Ambiguous a => $"ambiguous: {string.Join(" · ", a.Candidates.Select(c => c.Label))}",
        TargetResolution.Missing m => $"missing: {m.Reason}",
        TargetResolution.NoTarget => "nothing to point at",
        null => "not a step",
        _ => "unresolved",
    };

    private static Scope ResolveScope(string scope)
    {
        if (scope.Equals("screen", StringComparison.OrdinalIgnoreCase))
        {
            return Scope.WholeScreen;
        }

        if (scope.StartsWith("window:", StringComparison.OrdinalIgnoreCase))
        {
            var text = scope["window:".Length..];
            var match = TopLevelWindows.Enumerate()
                .FirstOrDefault(w => w.Title.Contains(text, StringComparison.OrdinalIgnoreCase))
                ?? throw new ArgumentException($"No visible window title contains \"{text}\".");
            Console.WriteLine($"Window: {match.Title} ({match.ProcessName})");
            return new Scope.Window(match.Hwnd, match.Title);
        }

        if (scope.StartsWith("region:", StringComparison.OrdinalIgnoreCase) && ParseRegion(scope["region:".Length..]) is { } region)
        {
            return new Scope.Region(region);
        }

        throw new ArgumentException($"Unknown scope \"{scope}\". Use screen, window:<title> or region:l,t,r,b.");
    }

    private static PixelRect? ParseRegion(string text)
    {
        var parts = text.Split(',');
        if (parts.Length != 4)
        {
            return null;
        }

        var edges = new int[4];
        for (var i = 0; i < 4; i++)
        {
            if (!int.TryParse(parts[i].Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out edges[i]))
            {
                return null;
            }
        }

        var rect = PixelRect.FromEdges(edges[0], edges[1], edges[2], edges[3]);
        return rect.IsEmpty ? null : rect;
    }

    private static bool TryParse(string[] args, out Options options, out string error)
    {
        options = new Options();
        error = string.Empty;
        var history = new List<string>();
        for (var i = 0; i < args.Length; i++)
        {
            string? Next() => i + 1 < args.Length ? args[++i] : null;
            switch (args[i])
            {
                case "--task":
                    options = options with { Task = Next() ?? string.Empty };
                    break;
                case "--provider":
                    options = options with { Provider = Next() };
                    break;
                case "--scope":
                    options = options with { Scope = Next() ?? string.Empty };
                    break;
                case "--out":
                    options = options with { Out = Next() ?? string.Empty };
                    break;
                case "--history":
                    if (Next() is { Length: > 0 } line)
                    {
                        history.Add(line);
                    }

                    break;
                case "--delay":
                    if (!int.TryParse(Next(), NumberStyles.None, CultureInfo.InvariantCulture, out var seconds))
                    {
                        error = "--delay needs a whole number of seconds.";
                        return false;
                    }

                    options = options with { Delay = TimeSpan.FromSeconds(seconds) };
                    break;
                default:
                    error = $"Unknown argument: {args[i]}";
                    return false;
            }
        }

        if (string.IsNullOrWhiteSpace(options.Task))
        {
            error = "--task \"<text>\" is required.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(options.Scope))
        {
            error = "--scope needs screen, window:<title> or region:l,t,r,b.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(options.Out))
        {
            options = options with { Out = Path.Combine("frames", "plan-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)) };
        }

        options = options with { History = history };
        return true;
    }

    private sealed record Options
    {
        public string Task { get; init; } = string.Empty;

        public string? Provider { get; init; }

        public string Scope { get; init; } = "screen";

        public string Out { get; init; } = string.Empty;

        public TimeSpan Delay { get; init; }

        public IReadOnlyList<string> History { get; init; } = [];
    }
}
