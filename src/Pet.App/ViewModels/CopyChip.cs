using CommunityToolkit.Mvvm.ComponentModel;

namespace Pet.App.ViewModels;

/// <summary>
/// One "Copy …" chip under the step card: what to put on the clipboard and what the chip says. The caption turns to
/// "Copied" for a moment after the copy (<see cref="IsCopied"/>). Holds state only; the view model does the copying.
/// </summary>
/// <param name="label">The caption while idle ("Copy link").</param>
/// <param name="value">What goes on the clipboard.</param>
public sealed partial class CopyChip(string label, string value) : ObservableObject
{
    /// <summary>The caption while idle ("Copy link", "Copy command").</summary>
    public string Label { get; } = label;

    /// <summary>What goes on the clipboard.</summary>
    public string Value { get; } = value;

    /// <summary>True for a moment after the value was copied.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Caption))]
    private bool _isCopied;

    /// <summary>What the chip shows now: "Copied" right after a copy, otherwise <see cref="Label"/>.</summary>
    public string Caption => IsCopied ? "Copied" : Label;
}
