using System.ComponentModel;
using System.Diagnostics;
using System.IO;

namespace Pet.App.ViewModels;

/// <summary>
/// Opens a web link in the default browser or a file system path in Explorer, for the Open buttons of snippet blocks.
/// Only those two: a link must be http(s), and a path is shown, never started (a file is selected in its folder).
/// </summary>
internal static class ShellOpen
{
    /// <summary>Opens <paramref name="url"/> in the default browser.</summary>
    /// <returns>Null when it opened, else why not.</returns>
    public static string? Link(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
        {
            return "Only web links (http or https) open from here.";
        }

        try
        {
            using var _ = Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            return null;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            return $"Couldn't open the link ({ex.Message}).";
        }
    }

    /// <summary>
    /// True when <paramref name="path"/> is a local path that is neither a file nor a folder. A network path is not
    /// checked here (that can stall the UI thread); <see cref="PathAsync"/> checks it off the UI thread.
    /// </summary>
    public static bool IsMissingLocally(string path)
    {
        var full = Expand(path);
        return !full.StartsWith(@"\\", StringComparison.Ordinal) && !File.Exists(full) && !Directory.Exists(full);
    }

    /// <summary>Shows a file selected in its folder, or opens a folder, in Explorer; nothing when it does not exist.</summary>
    /// <returns>Null when Explorer opened, else why not.</returns>
    public static async Task<string?> PathAsync(string path)
    {
        var full = Expand(path);
        var (isFile, isFolder) = await Task.Run(() => (File.Exists(full), Directory.Exists(full)));
        if (!isFile && !isFolder)
        {
            return "That path doesn't exist on this computer.";
        }

        try
        {
            var arguments = isFile ? $"/select,\"{full}\"" : $"\"{full}\"";
            using var _ = Process.Start(new ProcessStartInfo("explorer.exe", arguments) { UseShellExecute = true });
            return null;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            return $"Couldn't open Explorer ({ex.Message}).";
        }
    }

    /// <summary>The path with environment variables expanded and a trailing separator dropped (unless it is a drive root).</summary>
    private static string Expand(string path)
    {
        var full = Environment.ExpandEnvironmentVariables(path.Trim());
        var trimmed = full.TrimEnd('\\', '/');
        return trimmed.Length > 2 ? trimmed : full;
    }
}
