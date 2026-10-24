using Pet.Common.Perception;

namespace Pet.App.ViewModels;

/// <summary>Lets the user choose a narrower scope on screen. Implemented by the shell, which owns the windows.</summary>
public interface IScopePicker
{
    /// <summary>Lets the user click a window; null when cancelled.</summary>
    Task<Scope?> PickWindowAsync();

    /// <summary>Lets the user drag a region; null when cancelled.</summary>
    Task<Scope?> DrawRegionAsync();
}
