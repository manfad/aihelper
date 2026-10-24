using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Pet.Common.Reasoning;
using Pet.Common.Settings;

namespace Pet.App.Views.Settings;

/// <summary>Advanced settings: UI Automation scan limits, the screenshot size sent to a model, and the debug overlay.</summary>
public partial class AdvancedSection : UserControl, ISettingsSection
{
    private readonly SettingsContext _context;

    /// <summary>Creates the section.</summary>
    public AdvancedSection(SettingsContext context)
    {
        _context = context;
        InitializeComponent();
    }

    /// <inheritdoc />
    public string Title => "Advanced";

    /// <inheritdoc />
    public string Applies => "Scan limits apply to the next session; the screenshot size and the overlay at once.";

    /// <inheritdoc />
    public Geometry Icon => SectionIcons.Advanced;

    /// <inheritdoc />
    public void Refresh()
    {
        var s = _context.Settings.Current;
        DeepDepth.Text = Text(s.Scan.DeepDepth);
        DeepCap.Text = Text(s.Scan.DeepElementCap);
        ShallowDepth.Text = Text(s.Scan.ShallowDepth);
        ShallowCap.Text = Text(s.Scan.ShallowElementCap);
        LongEdge.Text = Text(s.ImageLongEdge);
        OverlayBox.IsChecked = s.ShowDebugOverlay;
    }

    private static string Text(int value) => value.ToString(CultureInfo.InvariantCulture);

    private void OnApply(object sender, RoutedEventArgs e)
    {
        var s = _context.Settings.Current;
        var scan = new ScanSettings
        {
            DeepDepth = Read(DeepDepth, s.Scan.DeepDepth, 1, 30),
            DeepElementCap = Read(DeepCap, s.Scan.DeepElementCap, 20, 2000),
            ShallowDepth = Read(ShallowDepth, s.Scan.ShallowDepth, 0, 10),
            ShallowElementCap = Read(ShallowCap, s.Scan.ShallowElementCap, 0, 500),
        };
        var edge = Read(LongEdge, s.ImageLongEdge, 512, ModelImage.MaxLongEdge);
        _context.Settings.Update(c => c with { Scan = scan, ImageLongEdge = edge });
        Status.Text = "Saved (values outside the allowed range were clamped).";
        Refresh();
    }

    private static int Read(TextBox box, int fallback, int min, int max) =>
        int.TryParse(box.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? Math.Clamp(value, min, max) : fallback;

    private void OnOverlayChanged(object sender, RoutedEventArgs e) =>
        _context.Settings.Update(s => s with { ShowDebugOverlay = OverlayBox.IsChecked == true });
}
