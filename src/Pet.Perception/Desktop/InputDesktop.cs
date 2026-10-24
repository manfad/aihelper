using Pet.Perception.Interop;

namespace Pet.Perception.Desktop;

/// <summary>
/// Which desktop receives input (plan section 3.1). While a UAC prompt or the lock screen is up, input goes to the secure
/// desktop, which this app can neither capture nor draw over.
/// </summary>
public static class InputDesktop
{
    /// <summary>True when input goes to the normal desktop; false while the secure desktop is up.</summary>
    public static bool IsDefault() => Win32.InputDesktopIsDefault();
}
