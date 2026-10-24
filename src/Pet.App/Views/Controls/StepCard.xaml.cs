using System.Windows;
using System.Windows.Controls;

namespace Pet.App.Views.Controls;

/// <summary>
/// One step of guidance as a block of text: a short status with optional progress, an optional heading, an optional
/// badge (what kind of action), the body, a smaller detail line and an optional note shown as the body's tooltip.
/// Every part except the body collapses when empty. Non-interactive; to make it do something, place controls beside
/// it rather than inside it.
/// </summary>
public partial class StepCard : UserControl
{
    /// <summary>Short status line (e.g. the session state).</summary>
    public static readonly DependencyProperty StatusProperty = Register(nameof(Status));

    /// <summary>Optional progress text at the right of the status line ("step 2 of ~6").</summary>
    public static readonly DependencyProperty ProgressProperty = Register(nameof(Progress));

    /// <summary>Optional heading; hidden when empty.</summary>
    public static readonly DependencyProperty HeadingProperty = Register(nameof(Heading));

    /// <summary>Optional badge above the body (e.g. "Click"); hidden when empty.</summary>
    public static readonly DependencyProperty BadgeProperty = Register(nameof(Badge));

    /// <summary>Main text of the step.</summary>
    public static readonly DependencyProperty BodyProperty = Register(nameof(Body));

    /// <summary>Smaller line under the body (e.g. what should happen next); hidden when empty.</summary>
    public static readonly DependencyProperty DetailProperty = Register(nameof(Detail));

    /// <summary>Tooltip of the body (e.g. why); none when empty.</summary>
    public static readonly DependencyProperty NoteProperty = Register(nameof(Note));

    /// <summary>Creates the control.</summary>
    public StepCard() => InitializeComponent();

    /// <inheritdoc cref="StatusProperty" />
    public string Status
    {
        get => (string)GetValue(StatusProperty);
        set => SetValue(StatusProperty, value);
    }

    /// <inheritdoc cref="ProgressProperty" />
    public string Progress
    {
        get => (string)GetValue(ProgressProperty);
        set => SetValue(ProgressProperty, value);
    }

    /// <inheritdoc cref="HeadingProperty" />
    public string Heading
    {
        get => (string)GetValue(HeadingProperty);
        set => SetValue(HeadingProperty, value);
    }

    /// <inheritdoc cref="BadgeProperty" />
    public string Badge
    {
        get => (string)GetValue(BadgeProperty);
        set => SetValue(BadgeProperty, value);
    }

    /// <inheritdoc cref="BodyProperty" />
    public string Body
    {
        get => (string)GetValue(BodyProperty);
        set => SetValue(BodyProperty, value);
    }

    /// <inheritdoc cref="DetailProperty" />
    public string Detail
    {
        get => (string)GetValue(DetailProperty);
        set => SetValue(DetailProperty, value);
    }

    /// <inheritdoc cref="NoteProperty" />
    public string Note
    {
        get => (string)GetValue(NoteProperty);
        set => SetValue(NoteProperty, value);
    }

    private static DependencyProperty Register(string name) =>
        DependencyProperty.Register(name, typeof(string), typeof(StepCard), new PropertyMetadata(string.Empty));
}
