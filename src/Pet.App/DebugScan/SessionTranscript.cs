using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using Pet.App.ViewModels;
using Pet.Engine;

namespace Pet.App.DebugScan;

/// <summary>
/// The M3 session transcript: while "Save debug frames" is on, every engine trace entry of a guidance session is appended
/// as one JSON line to <c>%LOCALAPPDATA%\aihelper\sessions\&lt;yyyyMMdd-HHmmss&gt;.jsonl</c>:
/// <c>{"t": "&lt;ISO time&gt;", "ms": &lt;since the session started&gt;, "kind": "...", "data": {...}}</c>. Kinds include session,
/// state, event, plan, step, verify-start, sample, checks, verify, verified, waiting, target-moved, scroll-hint,
/// target-lost, restored, resume, nudge, clarify, confused, complete, and since M4 capture, screen-unavailable,
/// screen-back, notice, clarify-model, dialog-closeup, scope-question, scope-answer, user (Done, Skip, Back and
/// It's-not-there presses) and the *-error fallbacks. Entries hold
/// texts, timings and rectangles only: never images, never keys, never edit-box values, never OCR text; windows on the
/// exclusion list arrive without titles. Off, nothing is written. Writing is best effort and never breaks a session.
/// </summary>
internal sealed class SessionTranscript(string folder, Func<bool> enabled) : ISessionTrace, ISessionTranscripts
{
    private static readonly JsonSerializerOptions Json = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly Stopwatch _clock = new();
    private string? _file;

    /// <summary><c>%LOCALAPPDATA%\aihelper\sessions</c>.</summary>
    public static string DefaultFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "aihelper", "sessions");

    /// <inheritdoc />
    public void Begin(string task)
    {
        _file = null;
        _clock.Restart();
        if (enabled())
        {
            _file = NewFile();
        }
    }

    /// <inheritdoc />
    public void Record(string kind, object? data)
    {
        if (!enabled())
        {
            return;
        }

        // Turned on mid-session: start a transcript from here.
        _file ??= NewFile();
        if (!_clock.IsRunning)
        {
            _clock.Start();
        }

        try
        {
            var line = JsonSerializer.Serialize(
                new
                {
                    t = DateTimeOffset.Now.ToString("O", CultureInfo.InvariantCulture),
                    ms = _clock.ElapsedMilliseconds,
                    kind,
                    data,
                },
                Json);
            Directory.CreateDirectory(folder);
            File.AppendAllText(_file, line + Environment.NewLine);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or JsonException)
        {
            // Debug output is best effort.
        }
    }

    /// <inheritdoc />
    public void OpenFolder()
    {
        Directory.CreateDirectory(folder);
        using var _ = Process.Start(new ProcessStartInfo("explorer.exe", $"\"{folder}\"") { UseShellExecute = true });
    }

    /// <inheritdoc />
    public int DeleteAll()
    {
        if (!Directory.Exists(folder))
        {
            return 0;
        }

        _file = null;
        var removed = 0;
        foreach (var file in Directory.EnumerateFiles(folder, "*.jsonl").ToList())
        {
            try
            {
                File.Delete(file);
                removed++;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Open in a viewer; leave it and keep going.
            }
        }

        return removed;
    }

    private string NewFile() =>
        Path.Combine(folder, DateTimeOffset.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".jsonl");
}
