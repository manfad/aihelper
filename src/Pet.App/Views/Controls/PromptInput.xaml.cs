using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Pet.App.Views.Controls;

/// <summary>
/// A text box with a placeholder and a submit button. Enter submits (Shift+Enter inserts a newline).
/// It owns keyboard handling for its own text box only; what "submit" means is the adopter's command.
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

    /// <summary>Caption of the submit button.</summary>
    public static readonly DependencyProperty SubmitLabelProperty = DependencyProperty.Register(
        nameof(SubmitLabel), typeof(string), typeof(PromptInput), new PropertyMetadata("Send"));

    /// <summary>Executed by the submit button and by Enter.</summary>
    public static readonly DependencyProperty SubmitCommandProperty = DependencyProperty.Register(
        nameof(SubmitCommand), typeof(ICommand), typeof(PromptInput), new PropertyMetadata(null));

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

    /// <inheritdoc cref="SubmitLabelProperty" />
    public string SubmitLabel
    {
        get => (string)GetValue(SubmitLabelProperty);
        set => SetValue(SubmitLabelProperty, value);
    }

    /// <inheritdoc cref="SubmitCommandProperty" />
    public ICommand? SubmitCommand
    {
        get => (ICommand?)GetValue(SubmitCommandProperty);
        set => SetValue(SubmitCommandProperty, value);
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
