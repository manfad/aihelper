using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Pet.App.Views.Controls;

/// <summary>
/// One rounded field: a text box with a placeholder and, at its right edge, the adopter's <see cref="Trailing"/> content
/// and a round Send button. Enter submits (Shift+Enter inserts a newline). It owns keyboard handling for its own text box
/// only; what "submit" means is the adopter's command, and what sits in <see cref="Trailing"/> is the adopter's choice.
/// </summary>
public partial class PromptInput : UserControl
{
    /// <summary>The text being typed (two-way by default).</summary>
    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
        nameof(Text),
        typeof(string),
        typeof(PromptInput),
        new FrameworkPropertyMetadata(string.Empty, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));

    /// <summary>Hint shown while the text is empty.</summary>
    public static readonly DependencyProperty PlaceholderProperty = DependencyProperty.Register(
        nameof(Placeholder), typeof(string), typeof(PromptInput), new PropertyMetadata(string.Empty));

    /// <summary>Executed by the Send button and by Enter; the Send button greys out while it cannot execute.</summary>
    public static readonly DependencyProperty SubmitCommandProperty = DependencyProperty.Register(
        nameof(SubmitCommand), typeof(ICommand), typeof(PromptInput), new PropertyMetadata(null));

    /// <summary>
    /// What sits inside the field just left of the Send button (typically a row of <c>IconButton</c> buttons); beside the
    /// text box, never inside it.
    /// </summary>
    public static readonly DependencyProperty TrailingProperty = DependencyProperty.Register(
        nameof(Trailing), typeof(object), typeof(PromptInput), new PropertyMetadata(null));

    /// <summary>Creates the control.</summary>
    public PromptInput() => InitializeComponent();

    /// <inheritdoc cref="TextProperty" />
    public string Text
    {
        get => (string)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    /// <inheritdoc cref="PlaceholderProperty" />
    public string Placeholder
    {
        get => (string)GetValue(PlaceholderProperty);
        set => SetValue(PlaceholderProperty, value);
    }

    /// <inheritdoc cref="SubmitCommandProperty" />
    public ICommand? SubmitCommand
    {
        get => (ICommand?)GetValue(SubmitCommandProperty);
        set => SetValue(SubmitCommandProperty, value);
    }

    /// <inheritdoc cref="TrailingProperty" />
    public object? Trailing
    {
        get => GetValue(TrailingProperty);
        set => SetValue(TrailingProperty, value);
    }

    /// <summary>Moves keyboard focus into the text box.</summary>
    public void FocusInput()
    {
        Box.Focus();
        Keyboard.Focus(Box);
        Box.CaretIndex = Box.Text.Length;
    }

    private void OnBoxPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
        {
            return;
        }

        e.Handled = true;
        if (SubmitCommand?.CanExecute(null) == true)
        {
            SubmitCommand.Execute(null);
        }
    }
}
