using System.Diagnostics;
using System.IO;
using System.Text;

namespace Pet.App.Diagnostics;

/// <summary>
/// A tiny append-only text log at <c>%LOCALAPPDATA%\aihelper\logs\app.log</c> for window-level diagnostics and
/// unhandled exceptions. It never records screen content, element lists or keys; writing is best effort and
/// never throws. Lines are "time | source | message".
/// </summary>
internal static class AppLog
{
    private static readonly object Lock = new();
    private const long MaxBytes = 2 * 1024 * 1024;

    /// <summary>The log file path.</summary>
    public static string Path { get; } = System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "aihelper",
        "logs",
        "app.log");

    /// <summary>
    /// Opens the log in the program Windows associates with it (Notepad when there is none). The file is created first
    /// when it does not exist yet, so the menu entry always has something to open. Best effort; never throws.
    /// </summary>
    public static void Open()
    {
        try
        {
            lock (Lock)
            {
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
                using var _ = new FileStream(Path, FileMode.OpenOrCreate, FileAccess.Write, FileShare.ReadWrite);
            }

            try
            {
                using var shell = Process.Start(new ProcessStartInfo(Path) { UseShellExecute = true });
            }
            catch (System.ComponentModel.Win32Exception)
            {
                // No program is associated with .log files.
                using var notepad = Process.Start(new ProcessStartInfo("notepad.exe", $"\"{Path}\"") { UseShellExecute = true });
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            // Nothing to show; the menu entry simply does nothing.
        }
    }

    /// <summary>Appends one line. Safe to call from any thread.</summary>
    public static void Write(string source, string message)
    {
        try
        {
            var line = $"{DateTimeOffset.Now:HH:mm:ss.fff} | {source} | {message}{Environment.NewLine}";
            lock (Lock)
            {
                var folder = System.IO.Path.GetDirectoryName(Path);
                if (!string.IsNullOrEmpty(folder))
                {
                    Directory.CreateDirectory(folder);
                }

                if (File.Exists(Path) && new FileInfo(Path).Length > MaxBytes)
                {
                    File.Move(Path, Path + ".1", overwrite: true);
                }

                File.AppendAllText(Path, line, Encoding.UTF8);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Diagnostics must never take the app down.
        }
    }
}
