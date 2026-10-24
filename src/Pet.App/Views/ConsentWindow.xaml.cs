using System.Windows;
using Pet.App.Interop;
using Pet.Privacy;

namespace Pet.App.Views;

/// <summary>
/// The first-run consent window (plan section 7): a heading, the notice's sections and two buttons. It shows whatever
/// notice it is given and reports the answer; storing it is the caller's job. Closing it counts as declining.
/// </summary>
public partial class ConsentWindow : Window
{
    private readonly TaskCompletionSource<bool> _answer = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Creates the window for one notice.</summary>
    /// <param name="title">The heading.</param>
    /// <param name="sections">The notice's sections.</param>
    /// <param name="accept">Label of the accept button ("Allow Anthropic").</param>
    /// <param name="decline">Label of the decline button.</param>
    public ConsentWindow(string title, IReadOnlyList<NoticeSection> sections, string accept, string decline)
    {
        InitializeComponent();
        Heading.Text = title;
        Sections.ItemsSource = sections;
        AcceptButton.Content = accept;
        DeclineButton.Content = decline;
        Closed += (_, _) => _answer.TrySetResult(false);
    }

    /// <summary>Completes with true when the user accepts, false when they decline or close the window.</summary>
    public Task<bool> Answer => _answer.Task;

    /// <inheritdoc />
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        NativeWindow.ExcludeFromCapture(NativeWindow.HandleOf(this));
    }

    private void OnAccept(object sender, RoutedEventArgs e)
    {
        _answer.TrySetResult(true);
        Close();
    }

    private void OnDecline(object sender, RoutedEventArgs e)
    {
        _answer.TrySetResult(false);
        Close();
    }
}
