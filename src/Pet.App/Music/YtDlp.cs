using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Pet.App.Music;

/// <summary>A track found by <see cref="YtDlp.FindAsync"/>: its title, page and length (null when unknown).</summary>
public sealed record TrackInfo(string Id, string Title, string PageUrl, TimeSpan? Duration);

/// <summary>
/// yt-dlp.exe, fetched on first use (after the user agreed in the bubble) from the project's official GitHub release into
/// <c>%LOCALAPPDATA%\aihelper\tools</c>, checked against the release's SHA2-256SUMS before it is kept, and updated with
/// its own <c>-U</c> at most once a week (YouTube changes often and an old copy stops working). It only ever runs as a
/// hidden child process with an argument list (no shell), and a query is always passed after <c>--</c>, so text from
/// the bubble can never become an option.
/// </summary>
public sealed class YtDlp
{
    private const string ReleaseBase = "https://github.com/yt-dlp/yt-dlp/releases/latest/download/";
    private const string ExeName = "yt-dlp.exe";
    private static readonly TimeSpan UpdateEvery = TimeSpan.FromDays(7);
    private static readonly TimeSpan RunTimeout = TimeSpan.FromSeconds(60);

    /// <summary>Audio that Windows' own media player can play without ffmpeg: AAC in MP4.</summary>
    private const string AudioFormat = "bestaudio[ext=m4a]/bestaudio[acodec^=mp4a]";

    private readonly string _path;

    /// <summary>Uses (and installs to) <paramref name="path"/>.</summary>
    public YtDlp(string path) => _path = path;

    /// <summary>Where the app keeps its copy.</summary>
    public static string DefaultPath { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "aihelper", "tools", ExeName);

    /// <summary>True once the executable is in place.</summary>
    public bool IsInstalled => File.Exists(_path);

    private string UpdatedStamp => _path + ".updated";

    /// <summary>
    /// Downloads yt-dlp.exe and the release's checksum list, and keeps the executable only when its SHA-256 matches.
    /// </summary>
    public async Task InstallAsync(CancellationToken cancellationToken)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(3) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("aihelper");
        var sums = await http.GetStringAsync(ReleaseBase + "SHA2-256SUMS", cancellationToken).ConfigureAwait(false);
        var expected = ExpectedHash(sums) ?? throw new InvalidOperationException("the release lists no checksum for yt-dlp.exe");

        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var partial = _path + ".part";
        try
        {
            await using (var source = await http.GetStreamAsync(ReleaseBase + ExeName, cancellationToken).ConfigureAwait(false))
            await using (var target = File.Create(partial))
            {
                await source.CopyToAsync(target, cancellationToken).ConfigureAwait(false);
            }

            string actual;
            await using (var written = File.OpenRead(partial))
            {
                actual = Convert.ToHexString(await SHA256.HashDataAsync(written, cancellationToken).ConfigureAwait(false));
            }

            if (!actual.Equals(expected, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("the downloaded yt-dlp.exe does not match the release checksum");
            }

            File.Move(partial, _path, overwrite: true);
            File.WriteAllText(UpdatedStamp, string.Empty);
        }
        finally
        {
            File.Delete(partial);
        }
    }

    /// <summary>Runs <c>yt-dlp -U</c> when the last update is a week old (or <paramref name="force"/>); failures are ignored.</summary>
    public async Task UpdateAsync(bool force, CancellationToken cancellationToken)
    {
        if (!force && File.Exists(UpdatedStamp) && DateTime.UtcNow - File.GetLastWriteTimeUtc(UpdatedStamp) < UpdateEvery)
        {
            return;
        }

        await RunAsync(["-U"], cancellationToken).ConfigureAwait(false);
        File.WriteAllText(UpdatedStamp, string.Empty);
    }

    /// <summary>
    /// A link (a video, or a playlist: up to 50 of its tracks), or else up to <paramref name="count"/> YouTube search
    /// results for <paramref name="query"/>, live streams left out. Only titles and pages; the audio is looked up when a
    /// track plays.
    /// </summary>
    public async Task<IReadOnlyList<TrackInfo>> FindAsync(string query, int count, CancellationToken cancellationToken)
    {
        var target = IsLink(query) ? query : $"ytsearch{count}:{query}";
        // Live streams have no m4a audio (only HLS), so they are left out of the results.
        var (code, output, error) = await RunAsync(
            ["--flat-playlist", "--playlist-end", "50", "--match-filters", "live_status!=is_live", "--dump-json", "--no-warnings", "--", target],
            cancellationToken).ConfigureAwait(false);
        var tracks = new List<TrackInfo>();
        foreach (var line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (Parse(line) is { } track)
            {
                tracks.Add(track);
            }
        }

        return tracks.Count > 0 || code == 0 ? tracks : throw new InvalidOperationException(LastLine(error));
    }

    /// <summary>The direct address of the track's audio (valid for a few hours).</summary>
    public async Task<Uri> StreamAsync(TrackInfo track, CancellationToken cancellationToken)
    {
        var (code, output, error) = await RunAsync(
            ["-f", AudioFormat, "--no-playlist", "--get-url", "--no-warnings", "--", track.PageUrl],
            cancellationToken).ConfigureAwait(false);
        var first = output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault();
        return code == 0 && Uri.TryCreate(first, UriKind.Absolute, out var uri)
            ? uri
            : throw new InvalidOperationException(LastLine(error));
    }

    /// <summary>Saves the track's audio to <paramref name="file"/> (the fall-back when the stream does not open).</summary>
    public async Task DownloadAsync(TrackInfo track, string file, CancellationToken cancellationToken)
    {
        var (code, _, error) = await RunAsync(
            ["-f", AudioFormat, "--no-playlist", "--no-part", "--no-warnings", "-o", file, "--", track.PageUrl],
            cancellationToken).ConfigureAwait(false);
        if (code != 0 || !File.Exists(file))
        {
            throw new InvalidOperationException(LastLine(error));
        }
    }

    /// <summary>True for an http(s) link; anything else is a search.</summary>
    public static bool IsLink(string text) =>
        Uri.TryCreate(text, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp);

    private static string? ExpectedHash(string sums) =>
        sums.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(line => line.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .FirstOrDefault(parts => parts.Length == 2 && parts[1].TrimStart('*') == ExeName)?[0];

    private static TrackInfo? Parse(string line)
    {
        try
        {
            using var document = JsonDocument.Parse(line);
            var root = document.RootElement;
            var id = Text(root, "id");
            var page = Text(root, "webpage_url") ?? Text(root, "url");
            if (id is null || page is null || !IsLink(page))
            {
                return null;
            }

            TimeSpan? duration = root.TryGetProperty("duration", out var seconds) && seconds.ValueKind == JsonValueKind.Number
                ? TimeSpan.FromSeconds(seconds.GetDouble())
                : null;
            return new TrackInfo(id, Text(root, "title") ?? id, page, duration);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? Text(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 } text
            ? text
            : null;

    private static string LastLine(string error)
    {
        var last = error.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).LastOrDefault();
        return string.IsNullOrEmpty(last) ? "yt-dlp found nothing" : last.Replace("ERROR: ", string.Empty, StringComparison.Ordinal);
    }

    private async Task<(int Code, string Output, string Error)> RunAsync(IEnumerable<string> arguments, CancellationToken cancellationToken)
    {
        var start = new ProcessStartInfo(_path)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        start.Environment["PYTHONIOENCODING"] = "utf-8";
        start.ArgumentList.Add("--encoding");
        start.ArgumentList.Add("utf-8");
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start) ?? throw new InvalidOperationException("yt-dlp did not start");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(RunTimeout);
        var output = process.StandardOutput.ReadToEndAsync(timeout.Token);
        var error = process.StandardError.ReadToEndAsync(timeout.Token);
        try
        {
            await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            return (process.ExitCode, await output.ConfigureAwait(false), await error.ConfigureAwait(false));
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            if (cancellationToken.IsCancellationRequested)
            {
                throw;
            }

            throw new TimeoutException("yt-dlp took too long");
        }
    }
}
