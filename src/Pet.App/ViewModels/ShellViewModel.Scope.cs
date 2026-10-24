using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pet.Common.Perception;

namespace Pet.App.ViewModels;

/// <summary>Observation scope (plan section 1): chosen in the bubble's scope toggle, kept for this run only.</summary>
public sealed partial class ShellViewModel
{
    private readonly IScopePicker _scopePicker;

    /// <summary>What the pet looks at. Session-only; never persisted.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ScopeLabel))]
    private Scope _scope = Scope.WholeScreen;

    /// <summary>Label for the scope toggle ("Screen", "Window: Settings", "Region 800×600").</summary>
    public string ScopeLabel => Scope.Label;

    [RelayCommand]
    private void UseScreenScope() => Scope = Scope.WholeScreen;

    [RelayCommand]
    private async Task PickWindowAsync()
    {
        if (await _scopePicker.PickWindowAsync() is { } picked)
        {
            Scope = picked;
        }
    }

    [RelayCommand]
    private async Task DrawRegionAsync()
    {
        if (await _scopePicker.DrawRegionAsync() is { } drawn)
        {
            Scope = drawn;
        }
    }
}
