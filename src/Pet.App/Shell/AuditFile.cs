using System.Diagnostics;
using System.IO;
using Pet.App.ViewModels;
using Pet.Privacy;

namespace Pet.App.Shell;

/// <summary>The audit log as the menu and the settings window use it: count, open in Notepad, clear.</summary>
/// <param name="log">The log.</param>
internal sealed class AuditFile(AuditLog log) : IAuditFile
{
    /// <inheritdoc />
    public int Count => log.Count();

    /// <inheritdoc />
    public void Open()
    {
        try
        {
            if (!File.Exists(log.FilePath))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(log.FilePath)!);
                File.WriteAllText(log.FilePath, string.Empty);
            }

            using var _ = Process.Start(new ProcessStartInfo("notepad.exe", $"\"{log.FilePath}\"") { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            // Nothing to show; the menu entry simply does nothing.
        }
    }

    /// <inheritdoc />
    public bool Clear() => log.Clear();
}
