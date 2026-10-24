using System.Drawing.Imaging;
using System.Globalization;
using System.Text;
using Pet.Common.Geometry;
using Pet.Common.Perception;
using Pet.Common.Settings;
using Pet.Perception.Capture;
using Pet.Perception.Desktop;
using Pet.Perception.Ocr;
using Pet.Perception.Pipeline;
using Pet.Perception.Uia;
using Pet.Privacy;
using Pet.Reasoning;

namespace Pet.ScanCli;

/// <summary>
/// Runs the M1 perception pipeline once and writes a repeatable artifact: <c>model.json</c>, <c>frame.png</c>
/// (after blackout) and <c>summary.txt</c> (one timing line) in the output folder; with <c>--redact</c> (M5) also
/// <c>frame-redacted.png</c> and <c>model-redacted.json</c> after the full opt-in redaction. It captures the screen, so
/// only run it when you mean to. <c>--privacy</c> prints the privacy state without capturing. See docs/TESTING.md.
/// </summary>
internal static class Program
{
    private const string Usage =
        """
        Usage: Pet.ScanCli (--screen | --window <title substring> | --region l,t,r,b) --out <folder> [--delay <seconds>] [--redact]
               Pet.ScanCli --privacy

          --screen            whole primary monitor (default when no scope is given)
          --window <text>     the top-most visible window whose title contains <text> (case-insensitive)
          --region l,t,r,b    a rectangle in physical pixels (right/bottom exclusive)
          --out <folder>      where model.json, frame.png and summary.txt are written (created if missing)
          --delay <seconds>   wait before scanning, e.g. to open a menu (Ctrl+C cancels)
          --redact            also apply the full opt-in redaction (blurred edit boxes and e-mail / phone / card
                              numbers, whatever the settings say) and write frame-redacted.png beside frame.png,
                              plus model-redacted.json, so you can see what the blur does
          --privacy           print the current privacy state (the same text as /privacy in the bubble) and exit;
                              reads settings only: nothing is captured and no model is called

        The exclusion list from %LOCALAPPDATA%\aihelper\config.json (or the defaults) is applied and excluded
        windows are blacked out in frame.png. Your terminal window is part of the screen; use --delay and move it
        aside, or use --window / --region.
        """;

    private static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        if (!TryParse(args, out var options, out var error))
        {
            Console.Error.WriteLine(error);
            Console.Error.WriteLine(Usage);
            return 2;
        }

        if (options.Privacy)
        {
            var current = new SettingsStore(SettingsStore.DefaultPath).Load();
            Console.WriteLine(PrivacyReport.Describe(current, VisionModelRegistry.Create(current), new AuditLog(AuditLog.DefaultPath).Count()));
            return 0;
        }

        var gate = new CaptureGate();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            gate.CloseAll();
        };

        try
        {
            if (options.Delay > TimeSpan.Zero)
            {
                Console.WriteLine($"Scanning in {options.Delay.TotalSeconds:0} s…");
                await Task.Delay(options.Delay, gate.Revocation);
            }

            var scope = ResolveScope(options);
            var settings = new SettingsStore(SettingsStore.DefaultPath).Load();
            using var scanner = new UiaScanner();
            using var capture = ScreenCaptures.CreateDefault();
            var reader = new ScreenReader(new ScreenModelBuilder(scanner, tracker: null, scanner.Limits), capture, new WindowsOcrEngine());

            using var permit = gate.BeginOneShot("Local (ScanCli)");
            using var observation = await reader.ReadAsync(scope, ExclusionList.From(settings.Exclusions), permit);
            var jsonBytes = ScreenModelJson.CompactSize(observation.Model);
            var summary = ObservationSummary.OneLine(observation, jsonBytes);

            Directory.CreateDirectory(options.Out);
            await File.WriteAllTextAsync(Path.Combine(options.Out, "model.json"), ScreenModelJson.Serialize(observation.Model, indented: true));
            await File.WriteAllBytesAsync(Path.Combine(options.Out, "frame.png"), observation.Frame.Encode(ImageFormat.Png));
            var written = "model.json, frame.png and summary.txt";
            if (options.Redact)
            {
                // The full redaction after the blackout, exactly as before an upload (both kinds on), on the same frame.
                var redacted = Redactor.Redact(observation.Frame, observation.Model, new RedactionOptions(EditControls: true, PiiText: true));
                await File.WriteAllBytesAsync(Path.Combine(options.Out, "frame-redacted.png"), observation.Frame.Encode(ImageFormat.Png));
                await File.WriteAllTextAsync(Path.Combine(options.Out, "model-redacted.json"), ScreenModelJson.Serialize(redacted.Model, indented: true));
                summary += $"; redaction blurred {redacted.Blurred.Count} area(s)";
                written = "model.json, frame.png, frame-redacted.png, model-redacted.json and summary.txt";
            }

            await File.WriteAllTextAsync(Path.Combine(options.Out, "summary.txt"), summary + Environment.NewLine);

            Console.WriteLine(summary);
            Console.WriteLine($"Wrote {written} to {Path.GetFullPath(options.Out)}");
            return 0;
        }
        catch (OperationCanceledException)
        {
            Console.Error.WriteLine("Cancelled. Nothing was written.");
            return 1;
        }
        catch (Exception ex) when (ex is TimeoutException or ScopeUnavailableException or ScreenUnavailableException or InvalidOperationException or ArgumentException)
        {
            Console.Error.WriteLine($"Scan failed: {ex.Message}");
            return 1;
        }
    }

    private static Scope ResolveScope(Options options)
    {
        if (options.Region is { } region)
        {
            return new Scope.Region(region);
        }

        if (options.WindowTitle is not { } text)
        {
            return Scope.WholeScreen;
        }

        var match = TopLevelWindows.Enumerate()
            .FirstOrDefault(w => w.Title.Contains(text, StringComparison.OrdinalIgnoreCase))
            ?? throw new ArgumentException($"No visible window title contains \"{text}\".");
        Console.WriteLine($"Window: {match.Title} ({match.ProcessName})");
        return new Scope.Window(match.Hwnd, match.Title);
    }

    private static bool TryParse(string[] args, out Options options, out string error)
    {
        options = new Options();
        error = string.Empty;
        var scopes = 0;
        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            string? Next() => i + 1 < args.Length ? args[++i] : null;
            switch (arg)
            {
                case "--screen":
                    scopes++;
                    break;
                case "--window":
                    scopes++;
                    options = options with { WindowTitle = Next() };
                    if (string.IsNullOrWhiteSpace(options.WindowTitle))
                    {
                        error = "--window needs a title substring.";
                        return false;
                    }

                    break;
                case "--region":
                    scopes++;
                    if (ParseRegion(Next()) is not { } region)
                    {
                        error = "--region needs l,t,r,b with a positive width and height.";
                        return false;
                    }

                    options = options with { Region = region };
                    break;
                case "--out":
                    options = options with { Out = Next() ?? string.Empty };
                    break;
                case "--redact":
                    options = options with { Redact = true };
                    break;
                case "--privacy":
                    options = options with { Privacy = true };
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
                    error = $"Unknown argument: {arg}";
                    return false;
            }
        }

        if (scopes > 1)
        {
            error = "Choose one of --screen, --window or --region.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(options.Out) && !options.Privacy)
        {
            error = "--out <folder> is required.";
            return false;
        }

        return true;
    }

    private static PixelRect? ParseRegion(string? text)
    {
        var parts = text?.Split(',') ?? [];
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

    private sealed record Options
    {
        public string? WindowTitle { get; init; }

        public PixelRect? Region { get; init; }

        public string Out { get; init; } = string.Empty;

        public TimeSpan Delay { get; init; }

        public bool Redact { get; init; }

        public bool Privacy { get; init; }
    }
}
