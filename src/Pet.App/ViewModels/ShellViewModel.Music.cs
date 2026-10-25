using Pet.App.Music;
using Pet.Engine;

namespace Pet.App.ViewModels;

/// <summary>
/// Music in the bubble: <c>/play &lt;song, artist or link&gt;</c> (a bare <c>/play</c> or <c>/pause</c> toggles,
/// <c>/next</c> skips, <c>/quiet</c> stops) and the now-playing card beside the step card. The first <c>/play</c> asks
/// once, with chips, before yt-dlp is downloaded. Music never touches the guidance session or the capture gate, and
/// nothing about the screen is involved: only the typed search goes to YouTube, through yt-dlp.
/// </summary>
public sealed partial class ShellViewModel
{
    private const string PlayCommand = "/play";

    private MusicPlayer _musicPlayer = null!;

    /// <summary>The now-playing card (beside the step card, never inside it).</summary>
    public MusicCardViewModel Music { get; private set; } = null!;

    /// <summary>True while a track is audibly playing: at rest, the pet grooves.</summary>
    public bool IsMusicPlaying => Music.IsPlaying;

    /// <summary>True while any music is queued or being fetched (the menus offer Pause and Stop).</summary>
    public bool IsMusicOn => Music.IsVisible;

    private void AttachMusic(MusicPlayer player)
    {
        _musicPlayer = player;
        Music = new MusicCardViewModel(player);
        player.Changed += (_, _) =>
        {
            OnPropertyChanged(nameof(IsMusicPlaying));
            OnPropertyChanged(nameof(IsMusicOn));
        };
        player.Failed += (_, message) => ShowFeedbackLine(message, FeedbackLength.Long);
    }

    /// <summary>Handles the music commands; false when <paramref name="text"/> is not one.</summary>
    private bool TryMusicCommand(string text)
    {
        var word = text.Split(' ', 2)[0].ToLowerInvariant();
        var rest = text.Length > word.Length ? text[word.Length..].Trim() : string.Empty;
        switch (word)
        {
            case PlayCommand when rest.Length > 0:
                Play(text, rest);
                return true;
            case PlayCommand or "/pause" when rest.Length == 0:
                _musicPlayer.TogglePause();
                return true;
            case "/next" when rest.Length == 0:
                _musicPlayer.Next();
                return true;
            case "/quiet" when rest.Length == 0:
                _musicPlayer.Stop();
                return true;
            default:
                return false;
        }
    }

    private void Play(string asked, string query)
    {
        if (_musicPlayer.IsReady)
        {
            _ = _musicPlayer.PlayAsync(query);
            return;
        }

        // The one-time question takes the card's body, which a running task needs for its step.
        if (SessionState.IsSessionLive())
        {
            ShowFeedbackLine("Music needs a one-time setup: try /play again when this task is done.", FeedbackLength.Long);
            return;
        }

        LastAsk = asked;
        ClearStep();
        Reply = "To play music I use yt-dlp, a free open-source tool (about 18 MB), downloaded once from its official "
            + "GitHub release into %LOCALAPPDATA%\\aihelper\\tools and kept up to date there. Your search goes to YouTube "
            + "through it; nothing about your screen does. Download it now?";
        ShowChoices(
            ("Download yt-dlp", () => _ = InstallThenPlayAsync(query)),
            ("Not now", () => Reply = "Okay, no music for now. /play again whenever you like."));
    }

    private async Task InstallThenPlayAsync(string query)
    {
        Reply = string.Empty;
        if (await _musicPlayer.InstallAsync())
        {
            await _musicPlayer.PlayAsync(query);
        }
    }
}
