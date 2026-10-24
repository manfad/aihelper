using System.Windows;
using System.Windows.Controls;

namespace Pet.App.Views.Controls;

/// <summary>
/// A snippet shown as a code block: a rounded monospace field with the text on one line (read-only but selectable, cut
/// with an ellipsis, the full text in its tooltip) and a row of small buttons at its right edge. The buttons come from
/// the adopter through <see cref="Actions"/>; the block never knows what they do or what kind of text it shows.
/// </summary>
public partial class SnippetBlock : UserControl
{
    /// <summary>The snippet text.</summary>
    public static readonly DependencyProperty TextProperty =
        DependencyProperty.Register(nameof(Text), typeof(string), typeof(SnippetBlock), new PropertyMetadata(string.Empty));

    /// <summary>What sits at the block's right edge (typically a row of <c>IconButton</c> buttons).</summary>
    public static readonly DependencyProperty ActionsProperty =
        DependencyProperty.Register(nameof(Actions), typeof(object), typeof(SnippetBlock), new PropertyMetadata(null));

    /// <summary>Creates the control.</summary>
    public SnippetBlock() => InitializeComponent();

    /// <inheritdoc cref="TextProperty" />
    public string Text
    {
        get => (string)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    /// <inheritdoc cref="ActionsProperty" />
    public object? Actions
    {
        get => GetValue(ActionsProperty);
        set => SetValue(ActionsProperty, value);
    }
}
