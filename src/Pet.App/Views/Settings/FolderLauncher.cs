using System.Diagnostics;
using System.IO;

namespace Pet.App.Views.Settings;

/// <summary>Opens a folder in File Explorer, creating it first so the button always lands somewhere.</summary>
internal static class FolderLauncher
{
    /// <summary>Creates <paramref name="folder"/> if needed and shows it in Explorer.</summary>
    /// <returns>Null when it opened, else why not.</returns>
    public static string? Open(string folder)
    {
        try
        {
            Directory.CreateDirectory(folder);
            using var _ = Process.Start(new ProcessStartInfo("explorer.exe", $"\"{folder}\"") { UseShellExecute = true });
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            return $"Could not open {folder} ({ex.Message}).";
        }
    }
}
