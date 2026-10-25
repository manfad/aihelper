using System.Windows.Controls;

namespace Pet.App.Views.Controls;

/// <summary>
/// The now-playing card beside the step card: the title, a status or the time, and Pause / Next / Open on YouTube / Stop
/// as icon buttons beside the text. Bind its DataContext to a <see cref="ViewModels.MusicCardViewModel"/>; it has no
/// logic of its own.
/// </summary>
public partial class MusicCard : UserControl
{
    /// <summary>Creates the control.</summary>
    public MusicCard() => InitializeComponent();
}
