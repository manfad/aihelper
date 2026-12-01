using System.IO;
using System.Windows.Media;

namespace Pet.App.Music;

/// <summary>Where the music is.</summary>
public enum MusicState
{
    /// <summary>Nothing queued.</summary>
    Stopped,

    /// <summary>yt-dlp is being fetched (first use only).</summary>
    Installing,

    /// <summary>Searching, or reading a link.</summary>
    Finding,

    /// <summary>Looking up the track's audio and opening it.</summary>
    Loading,

    /// <summary>Playing.</summary>
    Playing,

    /// <summary>Paused by the user.</summary>
    Paused,
}

/// <summary>
/// The pet's music: one search (ten results, so Next plays another) or one link (a video or up to 50 tracks of a
/// playlist) becomes the queue, and each track's audio is streamed by WPF's <see cref="MediaPlayer"/> (Media Foundation:
/// AAC in MP4, so no ffmpeg). When a stream does not open, the track is saved once to a temporary folder and played from
/// there; that folder is emptied on Stop and on exit. A yt-dlp failure triggers one forced <c>-U</c> and a retry, since
/// the usual cause is a YouTube change. Create and use it on the UI thread: the media player belongs to it.
/// </summary>
public sealed class MusicPlayer : IDisposable
{
    private const int SearchResults = 10;

    private readonly YtDlp _ytDlp;
    private readonly string _cacheFolder;
    private readonly MediaPlayer _media = new() { Volume = 0.7 };
    private List<TrackInfo> _queue = [];
    private int _index = -1;
    private bool _triedFile;
    private CancellationTokenSource? _work;

    /// <summary>Plays through <paramref name="ytDlp"/>; fall-back files go to <paramref name="cacheFolder"/>.</summary>
    public MusicPlayer(YtDlp ytDlp, string cacheFolder)
    {
        _ytDlp = ytDlp;
        _cacheFolder = cacheFolder;
        _media.MediaOpened += (_, _) =>
        {
            if (State == MusicState.Loading)
            {
                SetState(MusicState.Playing);
            }
        };
        _media.MediaEnded += (_, _) => Next();
        _media.MediaFailed += (_, e) => OnMediaFailed(e.ErrorException);
    }

    /// <summary>Raised whenever the state or the track changes.</summary>
    public event EventHandler? Changed;

    /// <summary>Raised with a short sentence when something could not be found or played (the music stops).</summary>
    public event EventHandler<string>? Failed;

    /// <summary>The temporary folder for tracks that would not stream.</summary>
    public static string DefaultCacheFolder { get; } = Path.Combine(Path.GetTempPath(), "aihelper-music");

    /// <summary>The current state.</summary>
    public MusicState State { get; private set; }

    /// <summary>What was asked for, while it is being found.</summary>
    public string Query { get; private set; } = string.Empty;

    /// <summary>The track playing (or loading), if any.</summary>
    public TrackInfo? Current => _index >= 0 && _index < _queue.Count ? _queue[_index] : null;

    /// <summary>True when another track is queued.</summary>
    public bool HasNext => _index + 1 < _queue.Count;

    /// <summary>How far into the track.</summary>
    public TimeSpan Position => _media.Position;

    /// <summary>The track's length, from the media once open, else from the search result.</summary>
    public TimeSpan? Duration => _media.NaturalDuration.HasTimeSpan ? _media.NaturalDuration.TimeSpan : Current?.Duration;

    /// <summary>True once yt-dlp is in place (otherwise the bubble asks before <see cref="InstallAsync"/>).</summary>
    public bool IsReady => _ytDlp.IsInstalled;

    /// <summary>Fetches yt-dlp (the user agreed); raises <see cref="Failed"/> and returns false when that did not work.</summary>
    public async Task<bool> InstallAsync()
    {
        var token = Restart();
        SetState(MusicState.Installing);
        try
        {
            await _ytDlp.InstallAsync(token);
            SetState(MusicState.Stopped);
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        catch (Exception ex)
        {
            Fail($"I couldn't get yt-dlp: {ex.Message}");
            return false;
        }
    }

    /// <summary>Finds <paramref name="query"/> (a search or a link) and plays the first result; the queue is replaced.</summary>
    public async Task PlayAsync(string query)
    {
        var token = Restart();
        CloseMedia();
        _queue = [];
        _index = -1;
        Query = query;
        SetState(MusicState.Finding);
        try
        {
            await _ytDlp.UpdateAsync(force: false, token);
            var tracks = await RetryAfterUpdate(() => _ytDlp.FindAsync(query, SearchResults, token), token);
            if (tracks.Count == 0)
            {
                Fail($"I couldn't find anything for \"{query}\".");
                return;
            }

            _queue = [.. tracks];
            _index = 0;
            await OpenCurrentAsync(token);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            Fail($"I couldn't find that: {ex.Message}");
        }
    }

    /// <summary>Pauses, or carries on after a pause.</summary>
    public void TogglePause()
    {
        if (State == MusicState.Playing)
        {
            _media.Pause();
            SetState(MusicState.Paused);
        }
        else if (State == MusicState.Paused)
        {
            _media.Play();
            SetState(MusicState.Playing);
        }
    }

    /// <summary>Plays the next queued track, or stops after the last one.</summary>
    public void Next()
    {
        if (!HasNext)
        {
            Stop();
            return;
        }

        _index++;
        _ = OpenCurrentAsync(Restart());
    }

    /// <summary>Stops, forgets the queue and empties the temporary folder.</summary>
    public void Stop()
    {
        _work?.Cancel();
        CloseMedia();
        _queue = [];
        _index = -1;
        Query = string.Empty;
        ClearCache();
        SetState(MusicState.Stopped);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        Stop();
        _work?.Dispose();
    }

    private async Task OpenCurrentAsync(CancellationToken token)
    {
        if (Current is not { } track)
        {
            return;
        }

        CloseMedia();
        _triedFile = false;
        SetState(MusicState.Loading);
        try
        {
            var stream = await RetryAfterUpdate(() => _ytDlp.StreamAsync(track, token), token);
            token.ThrowIfCancellationRequested();
            _media.Open(stream);
            _media.Play();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            Fail($"I couldn't play \"{track.Title}\": {ex.Message}");
        }
    }

    /// <summary>The stream would not open: save the track once and play the file; a second failure stops.</summary>
    private async void OnMediaFailed(Exception? error)
    {
        if (Current is not { } track || State is not (MusicState.Loading or MusicState.Playing))
        {
            return;
        }

        if (_triedFile)
        {
            Fail($"I couldn't play \"{track.Title}\": {error?.Message ?? "Windows could not open it"}");
            return;
        }

        _triedFile = true;
        var token = Restart();
        try
        {
            Directory.CreateDirectory(_cacheFolder);
            var file = Path.Combine(_cacheFolder, $"{string.Concat(track.Id.Split(Path.GetInvalidFileNameChars()))}.m4a");
            if (!File.Exists(file))
            {
                await _ytDlp.DownloadAsync(track, file, token);
            }

            token.ThrowIfCancellationRequested();
            _media.Open(new Uri(file));
            _media.Play();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            Fail($"I couldn't play \"{track.Title}\": {ex.Message}");
        }
    }

    /// <summary>Runs <paramref name="call"/>; when yt-dlp fails, updates it once and tries again.</summary>
    private async Task<T> RetryAfterUpdate<T>(Func<Task<T>> call, CancellationToken token)
    {
        try
        {
            return await call();
        }
        catch (InvalidOperationException)
        {
            await _ytDlp.UpdateAsync(force: true, token);
            return await call();
        }
    }

    /// <summary>Cancels whatever was being found or loaded and returns the token for the new work.</summary>
    private CancellationToken Restart()
    {
        _work?.Cancel();
        _work?.Dispose();
        _work = new CancellationTokenSource();
        return _work.Token;
    }

    private void CloseMedia()
    {
        _media.Stop();
        _media.Close();
    }

    private void ClearCache()
    {
        try
        {
            if (Directory.Exists(_cacheFolder))
            {
                Directory.Delete(_cacheFolder, recursive: true);
            }
        }
        catch (IOException)
        {
            // A file still open is removed next time.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private void Fail(string message)
    {
        CloseMedia();
        _queue = [];
        _index = -1;
        SetState(MusicState.Stopped);
        Failed?.Invoke(this, message);
    }

    private void SetState(MusicState state)
    {
        State = state;
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
