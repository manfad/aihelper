using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Pet.App.Views.Controls;

/// <summary>
/// The chat card beside the step card: the conversation, "Thinking…", and New chat. Bind its DataContext to a
/// <see cref="ViewModels.ChatCardViewModel"/>. Its only logic is view logic: it scrolls to the newest line when one arrives
/// or the card appears.
/// </summary>
public partial class ChatCard : UserControl
{
    /// <summary>Creates the control.</summary>
    public ChatCard()
    {
        InitializeComponent();
        ((INotifyCollectionChanged)LinesList.Items).CollectionChanged += (_, _) => ScrollToNewest();
        IsVisibleChanged += (_, e) =>
        {
            if (e.NewValue is true)
            {
                ScrollToNewest();
            }
        };
    }

    private void ScrollToNewest() =>
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => Scroller.ScrollToEnd());
}
