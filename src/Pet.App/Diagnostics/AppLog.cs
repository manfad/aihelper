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
