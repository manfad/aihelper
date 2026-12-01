using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using Pet.App.Guidance;
using Pet.App.Interop;
using Pet.App.Views;
using Pet.Common.Geometry;
using Pet.Common.Reasoning;
using Pet.Common.Settings;
using Pet.Engine;
using Pet.Privacy;

namespace Pet.App.Training;

/// <summary>
/// Opt-in training screenshots ("Save training screenshots", off by default). Once the pet points at a step, the scope is
/// captured as the user sees it, pet, ring and arrow included, with excluded windows blacked out, and written to
/// <c>%LOCALAPPDATA%\aihelper\training\&lt;session&gt;\step-NN.png</c> beside <c>step-NN.json</c>: the task, the step, the
/// target and pet rectangles and, rewritten when it is known, how the step ended (verified, skip, back, not_there,
/// replaced by another step, or ended with the session). Nothing here is uploaded. Use on the UI thread.
/// </summary>
internal sealed class TrainingShots(
    ScreenObserver observer,
    CaptureGate gate,
    PetMover mover,
    PetWindow pet,
    GuidanceOverlay overlay,
    Func<PetSettings> settings,
    Func<string?> model,
    string folder)
{
    /// <summary>The pet's glide has ended when the step is raised; this lets the ring and arrow render.</summary>
    private static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(350);

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private string? _task;
    private string? _session;
    private int _count;
    private StepResponse? _lastStep;
    private Shot? _pending;

    /// <summary><c>%LOCALAPPDATA%\aihelper\training</c>.</summary>
    public static string DefaultFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "aihelper", "training");

    /// <summary>Opens the training folder in Explorer (created if missing).</summary>
    public static void OpenFolder()
    {
        Directory.CreateDirectory(DefaultFolder);
        using var _ = Process.Start(new ProcessStartInfo("explorer.exe", $"\"{DefaultFolder}\"") { UseShellExecute = true });
    }

    /// <summary>Deletes every training screenshot and its JSON; returns how many files went.</summary>
    public static int DeleteAll()
    {
        if (!Directory.Exists(DefaultFolder))
        {
            return 0;
        }

        var removed = 0;
        foreach (var file in Directory.EnumerateFiles(DefaultFolder, "step-*.*", SearchOption.AllDirectories).ToList())
        {
            try
            {
                File.Delete(file);
                removed++;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Open in a viewer; leave it.
            }
        }

        foreach (var directory in Directory.EnumerateDirectories(DefaultFolder))
        {
            try
            {
                if (!Directory.EnumerateFileSystemEntries(directory).Any())
                {
                    Directory.Delete(directory);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Recreated meanwhile, or in use.
            }
        }

        return removed;
    }

    /// <summary>A new session: the previous one's open step ends with it.</summary>
    public void Begin(string task)
    {
        Finish("ended");
        _task = task;
        _session = null;
        _count = 0;
        _lastStep = null;
    }

    /// <summary>A session transcript entry: the step's outcome when it decides one.</summary>
    public void Observe(string kind, object? data)
    {
        if (_pending is not { } shot)
        {
            return;
        }

        switch (kind)
        {
            case "verified":
                Finish("verified", Property(data, "how"));
                break;
            case "user" when Property(data, "action") is { } action:
                shot.Record.UserActions.Add(action);
                if (action == "done")
                {
                    // Done asks for a check; the verification (or the next step) decides.
                    Write(shot);
                }
                else
                {
                    Finish(action);
                }

                break;
            case "complete":
                Finish("ended");
                break;
        }
    }

    /// <summary>The pet points at a step: capture it once it has rendered (a re-raised step is not captured again).</summary>
    public void OnStepReady(StepReadyEventArgs e)
    {
        if (!settings().SaveTrainingShots || ReferenceEquals(e.Step, _lastStep))
        {
            return;
        }

        _lastStep = e.Step;
        Finish("replaced");
        _ = CaptureAsync(e);
    }

    /// <summary>The session is over (idle): the open step ends with it.</summary>
    public void End() => Finish("ended");

    private async Task CaptureAsync(StepReadyEventArgs e)
    {
        var step = e.Step;
        var shot = new Shot(++_count, new ShotRecord
        {
            Task = _task ?? string.Empty,
            Model = model(),
            Instruction = step.Instruction,
            Why = step.Why,
            Action = WireEnum<StepAction>.ToWire(step.Action),
            ActionDetail = step.ActionDetail,
            Target = new TargetRecord
            {
                Kind = step.Target is { } spec ? WireEnum<TargetKind>.ToWire(spec.Kind) : null,
                ElementId = step.Target?.ElementId,
                Text = step.Target?.Text,
                Confidence = step.Target?.Confidence,
                Rect = Box.Of(e.Target),
            },
        });
        _pending = shot;
        try
        {
            await Task.Delay(Settle);
            if (!ReferenceEquals(step, _lastStep))
            {
                return;
            }

            // Where the pet is as the screenshot is taken.
            var petRect = NativeWindow.GetRect(NativeWindow.HandleOf(pet));
            var hand = mover.HandAnchor();
            shot.Record.Pet = new PetRecord
            {
                Rect = Box.Of(petRect),
                Mini = pet.IsMini,
                Side = mover.Last?.Side.ToString(),
                Hand = new PointRecord(hand.X, hand.Y),
                VisibleInScreenshots = !settings().HidePetFromCapture,
            };
            shot.Record.Ring = overlay.Target is { } ring && ring == e.Target;

            using var permit = gate.TryAcquire();
            if (permit is null || await observer.CaptureTrainingShotAsync(permit, CancellationToken.None) is not { } capture)
            {
                return;
            }

            _session ??= DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            var directory = Path.Combine(folder, _session);
            Directory.CreateDirectory(directory);
            shot.Record.Time = DateTimeOffset.Now;
            shot.Record.Image = $"step-{shot.Number:00}.png";
            shot.Record.ImageArea = Box.Of(capture.Area);
            shot.Record.Redacted = capture.Redacted;
            shot.Directory = directory;
            await File.WriteAllBytesAsync(Path.Combine(directory, shot.Record.Image), capture.Png);
            Write(shot);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Best effort: a training shot never disturbs the session.
        }
    }

    private void Finish(string outcome, string? how = null)
    {
        if (_pending is not { } shot)
        {
            return;
        }

        _pending = null;
        shot.Record.Outcome = outcome;
        shot.Record.How = how;
        Write(shot);
    }

    /// <summary>Writes the shot's JSON once its image is on disk (an outcome that arrives first is written with it).</summary>
    private static void Write(Shot shot)
    {
        if (shot.Directory is not { } directory)
        {
            return;
        }

        var text = JsonSerializer.Serialize(shot.Record, Json);
        var path = Path.Combine(directory, $"step-{shot.Number:00}.json");
        shot.Writes = shot.Writes.ContinueWith(
            _ =>
            {
                try
                {
                    File.WriteAllText(path, text);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // Best effort.
                }
            },
            TaskScheduler.Default);
    }

    private static string? Property(object? data, string name) =>
        data is null ? null
            : JsonSerializer.SerializeToElement(data).TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
                ? value.GetString()
                : null;

    private sealed class Shot(int number, ShotRecord record)
    {
        public int Number { get; } = number;

        public ShotRecord Record { get; } = record;

        public string? Directory { get; set; }

        public Task Writes { get; set; } = Task.CompletedTask;
    }

    private sealed class ShotRecord
    {
        public string Task { get; init; } = string.Empty;

        public string? Model { get; init; }

        public DateTimeOffset? Time { get; set; }

        public string? Image { get; set; }

        public Box? ImageArea { get; set; }

        public bool Redacted { get; set; }

        public string Instruction { get; init; } = string.Empty;

        public string? Why { get; init; }

        public string Action { get; init; } = string.Empty;

        public string? ActionDetail { get; init; }

        public TargetRecord Target { get; init; } = new();

        public bool Ring { get; set; }

        public PetRecord? Pet { get; set; }

        public List<string> UserActions { get; } = [];

        public string? Outcome { get; set; }

        public string? How { get; set; }
    }

    private sealed class TargetRecord
    {
        public string? Kind { get; init; }

        public string? ElementId { get; init; }

        public string? Text { get; init; }

        public double? Confidence { get; init; }

        public Box? Rect { get; init; }
    }

    private sealed class PetRecord
    {
        public Box? Rect { get; init; }

        public bool Mini { get; init; }

        public string? Side { get; init; }

        public PointRecord? Hand { get; init; }

        public bool VisibleInScreenshots { get; init; }
    }

    private sealed record PointRecord(int X, int Y);

    private sealed record Box(int X, int Y, int Width, int Height)
    {
        public static Box? Of(PixelRect? rect) => rect is { } r ? new Box(r.Left, r.Top, r.Width, r.Height) : null;
    }
}
