using System.Windows;
using System.Windows.Controls;

namespace Pet.App.Views.Controls;

/// <summary>
/// One step of guidance as a line of text: a short status, an optional heading and the body.
/// Non-interactive; to make it do something, place controls beside it rather than inside it.
/// </summary>
public partial class StepCard : UserControl
{
    /// <summary>Short status line (e.g. the session state).</summary>
    public static readonly DependencyProperty StatusProperty = DependencyProperty.Register(
        nameof(Status), typeof(string), typeof(StepCard), new PropertyMetadata(string.Empty));

    /// <summary>Optional heading; hidden when empty.</summary>
    public static readonly DependencyProperty HeadingProperty = DependencyProperty.Register(
        nameof(Heading), typeof(string), typeof(StepCard), new PropertyMetadata(string.Empty));

    /// <summary>Main text of the step.</summary>
    public static readonly DependencyProperty BodyProperty = DependencyProperty.Register(
        nameof(Body), typeof(string), typeof(StepCard), new PropertyMetadata(string.Empty));

    /// <summary>Creates the control.</summary>
    public StepCard() => InitializeComponent();

    /// <inheritdoc cref="StatusProperty" />
    public string Status
    {
        get => (string)GetValue(StatusProperty);
        set => SetValue(StatusProperty, value);
    }

    /// <inheritdoc cref="HeadingProperty" />
    public string Heading
    {
        get => (string)GetValue(HeadingProperty);
        set => SetValue(HeadingProperty, value);
    }

    /// <inheritdoc cref="BodyProperty" />
    public string Body
    {
        get => (string)GetValue(BodyProperty);
        set => SetValue(BodyProperty, value);
    }
}
