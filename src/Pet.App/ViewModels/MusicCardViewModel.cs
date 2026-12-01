using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pet.App.Music;

namespace Pet.App.ViewModels;

/// <summary>
/// The now-playing card (composed in the bubble beside the step card, never inside it): what plays, how far, and Pause /
/// Next / Stop / Open on YouTube. Mirrors <see cref="MusicPlayer"/>; the time line ticks twice a second while shown.
/// </summary>
public sealed partial class MusicCardViewModel : ObservableObject
{
    private readonly MusicPlayer _player;
    private readonly DispatcherTimer _clock;

    /// <summary>Mirrors <paramref name="player"/>.</summary>
    public MusicCardViewModel(MusicPlayer player)
    {
        _player = player;
        _clock = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(500) };
        _clock.Tick += (_, _) => OnPropertyChanged(nameof(Time));
        player.Changed += (_, _) => Refresh();
    }

    /// <summary>True while anything is queued, found or fetched.</summary>
    public bool IsVisible => _player.State != MusicState.Stopped;

    /// <summary>True while a track is audibly playing (the pet grooves).</summary>
    public bool IsPlaying => _player.State == MusicState.Playing;

    /// <summary>The track's title, or what is being looked for.</summary>
    public string Title => _player.Current?.Title ?? (_player.Query.Length > 0 ? _player.Query : "Music");

    /// <summary>A short status under the title; empty while playing.</summary>
    public string Status => _player.State switch
    {
        MusicState.Installing => "Getting yt-dlp…",
        MusicState.Finding => "Looking for it…",
        MusicState.Loading => "Loading…",
        MusicState.Paused => "Paused",
        _ => string.Empty,
    };

    /// <summary>"1:23 / 3:45" once a track plays (or just the position when the length is unknown).</summary>
    public string Time => _player.State is MusicState.Playing or MusicState.Paused
        ? _player.Duration is { } length ? $"{Format(_player.Position)} / {Format(length)}" : Format(_player.Position)
        : string.Empty;

    /// <summary>The pause button's label, for its tooltip and screen readers.</summary>
    public string PauseLabel => _player.State == MusicState.Paused ? "Play" : "Pause";

    private bool CanTogglePause => _player.State is MusicState.Playing or MusicState.Paused;

    private bool CanNext => _player.HasNext && _player.State is MusicState.Playing or MusicState.Paused or MusicState.Loading;

    private bool CanOpenPage => _player.Current is not null;

    /// <summary>Pauses, or carries on.</summary>
    [RelayCommand(CanExecute = nameof(CanTogglePause))]
    private void TogglePause() => _player.TogglePause();

    /// <summary>Plays the next result.</summary>
    [RelayCommand(CanExecute = nameof(CanNext))]
    private void Next() => _player.Next();

    /// <summary>Stops the music.</summary>
    [RelayCommand]
    private void Stop() => _player.Stop();

    /// <summary>Opens the track's page in the browser.</summary>
    [RelayCommand(CanExecute = nameof(CanOpenPage))]
    private void OpenPage()
    {
        if (_player.Current is { } track)
        {
            ShellOpen.Link(track.PageUrl);
        }
    }

    private static string Format(TimeSpan time) =>
        time.TotalHours >= 1 ? time.ToString(@"h\:mm\:ss") : time.ToString(@"m\:ss");

    private void Refresh()
    {
        if (IsVisible)
        {
            _clock.Start();
        }
        else
        {
            _clock.Stop();
        }

        OnPropertyChanged(string.Empty);
        TogglePauseCommand.NotifyCanExecuteChanged();
        NextCommand.NotifyCanExecuteChanged();
        OpenPageCommand.NotifyCanExecuteChanged();
    }
}
