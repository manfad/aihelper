using System.Windows.Media;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pet.App.Views.Controls;

namespace Pet.App.ViewModels;

/// <summary>
/// One icon button at the edge of a snippet block: its icon, tooltip and accessible name, and what it does. When the work
/// reports success (a copy), the icon turns into a check mark for a moment (<see cref="IsDone"/>). Holds state only; the
/// work is a delegate supplied by <see cref="SnippetBlocks"/>.
/// </summary>
public sealed partial class SnippetAction : ObservableObject
{
    private static readonly TimeSpan DoneShownFor = TimeSpan.FromSeconds(1.5);
    private readonly Geometry _icon;
    private readonly Func<Task<bool>> _work;
    private DispatcherTimer? _doneTimer;

    /// <summary>Creates the button.</summary>
    /// <param name="name">The accessible name ("Copy command", "Run command").</param>
    /// <param name="toolTip">What the tooltip says.</param>
    /// <param name="icon">The idle icon (one of <see cref="Icons"/>).</param>
    /// <param name="work">What a click does; returns true to show the check mark (a copy that landed on the clipboard).</param>
    /// <param name="isAvailable">False when the button can do nothing (a path that does not exist); the tooltip says why.</param>
    public SnippetAction(string name, string toolTip, Geometry icon, Func<Task<bool>> work, bool isAvailable = true)
    {
        Name = name;
        ToolTip = toolTip;
        IsAvailable = isAvailable;
        _icon = icon;
        _work = work;
        Command = new AsyncRelayCommand(ExecuteAsync, () => IsAvailable);
    }

    /// <summary>The accessible name.</summary>
    public string Name { get; }

    /// <summary>The tooltip.</summary>
    public string ToolTip { get; }

    /// <summary>False when the button can do nothing (it shows disabled, with its tooltip).</summary>
    public bool IsAvailable { get; }

    /// <summary>True for a moment after the work succeeded.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Icon))]
    private bool _isDone;

    /// <summary>The icon shown now: a check mark right after success, otherwise the idle icon.</summary>
    public Geometry Icon => IsDone ? Icons.Check : _icon;

    /// <summary>Does the work.</summary>
    public IAsyncRelayCommand Command { get; }

    private async Task ExecuteAsync()
    {
        if (!await _work())
        {
            return;
        }

        IsDone = true;
        _doneTimer ??= CreateDoneTimer();
        _doneTimer.Stop();
        _doneTimer.Start();
    }

    private DispatcherTimer CreateDoneTimer()
    {
        var timer = new DispatcherTimer { Interval = DoneShownFor };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            IsDone = false;
        };
        return timer;
    }
}
