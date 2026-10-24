using System.Globalization;
using System.Windows;
using System.Windows.Controls;

namespace Pet.App.Views.Controls;

/// <summary>
/// One step of guidance as a block of text, top to bottom: an optional heading (a small muted line, e.g. what was asked),
/// an optional badge shown as an uppercase eyebrow (e.g. "CLICK"), the body in large type, a muted detail line, and an
/// optional note shown as the body's tooltip. Every part except the body collapses when empty. Non-interactive; to make
/// it do something, place controls beside it rather than inside it.
/// </summary>
public partial class StepCard : UserControl
{
    /// <summary>Optional heading above everything else; hidden when empty.</summary>
    public static readonly DependencyProperty HeadingProperty = Register(nameof(Heading));

    /// <summary>Optional eyebrow above the body (e.g. "Click"; shown uppercase); hidden when empty.</summary>
    public static readonly DependencyProperty BadgeProperty = DependencyProperty.Register(
        nameof(Badge),
        typeof(string),
        typeof(StepCard),
        new PropertyMetadata(string.Empty, (d, e) => d.SetValue(BadgeTextPropertyKey, Upper(e.NewValue as string))));

    /// <summary>Main text of the step.</summary>
    public static readonly DependencyProperty BodyProperty = Register(nameof(Body));

    /// <summary>Smaller line under the body (e.g. what should happen next); hidden when empty.</summary>
    public static readonly DependencyProperty DetailProperty = Register(nameof(Detail));

    /// <summary>Tooltip of the body (e.g. why); none when empty.</summary>
    public static readonly DependencyProperty NoteProperty = Register(nameof(Note));

    private static readonly DependencyPropertyKey BadgeTextPropertyKey = DependencyProperty.RegisterReadOnly(
        nameof(BadgeText), typeof(string), typeof(StepCard), new PropertyMetadata(string.Empty));

    /// <summary>The badge as the eyebrow shows it (uppercase; XAML cannot change the case of bound text).</summary>
    public static readonly DependencyProperty BadgeTextProperty = BadgeTextPropertyKey.DependencyProperty;

    /// <summary>Creates the control.</summary>
    public StepCard() => InitializeComponent();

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

    /// <inheritdoc cref="BadgeTextProperty" />
    public string BadgeText => (string)GetValue(BadgeTextProperty);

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

    private static string Upper(string? text) => string.IsNullOrEmpty(text) ? string.Empty : text.ToUpper(CultureInfo.CurrentCulture);

    private static DependencyProperty Register(string name) =>
        DependencyProperty.Register(name, typeof(string), typeof(StepCard), new PropertyMetadata(string.Empty));
}
