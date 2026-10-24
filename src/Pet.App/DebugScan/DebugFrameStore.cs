using System.Diagnostics;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using Pet.App.ViewModels;
using Pet.Perception.Pipeline;

namespace Pet.App.DebugScan;

/// <summary>
/// The debug frames folder (plan section 4.1): when "Save debug frames" is on, each scan writes its redacted frame
/// (<c>frame-&lt;timestamp&gt;.png</c>) and model (<c>model-&lt;timestamp&gt;.json</c>) here. Nothing is written otherwise.
/// </summary>
internal sealed class DebugFrameStore(string folder) : IDebugFrames
{
    /// <summary><c>%LOCALAPPDATA%\aihelper\frames</c>.</summary>
    public static string DefaultFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "aihelper", "frames");

    /// <summary>Writes the observation's frame (already blacked out) and its indented model JSON.</summary>
    /// <returns>The file name stem used for both files.</returns>
    public async Task<string> SaveAsync(Observation observation, string modelJson)
    {
        var stem = observation.Model.CapturedAt.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture);
        var png = await Task.Run(() => observation.Frame.Encode(ImageFormat.Png));
        Directory.CreateDirectory(folder);
        await File.WriteAllBytesAsync(Path.Combine(folder, $"frame-{stem}.png"), png);
        await File.WriteAllTextAsync(Path.Combine(folder, $"model-{stem}.json"), modelJson);
        return stem;
    }

    /// <summary>
    /// Writes one model exchange of a guidance step: the JPEG the model saw, the screen model, the request (packed text
    /// context, no image bytes, no key) and the response, all named <c>&lt;kind&gt;-&lt;stem&gt;</c>.
    /// </summary>
    public async Task SaveExchangeAsync(string stem, byte[] jpeg, string modelJson, string requestJson, string responseJson)
    {
        Directory.CreateDirectory(folder);
        await File.WriteAllBytesAsync(Path.Combine(folder, $"frame-{stem}.jpg"), jpeg);
        await File.WriteAllTextAsync(Path.Combine(folder, $"model-{stem}.json"), modelJson);
        await File.WriteAllTextAsync(Path.Combine(folder, $"request-{stem}.json"), requestJson);
        await File.WriteAllTextAsync(Path.Combine(folder, $"response-{stem}.json"), responseJson);
    }

    /// <inheritdoc />
    public void OpenFolder()
    {
        Directory.CreateDirectory(folder);
        using var _ = Process.Start(new ProcessStartInfo("explorer.exe", $"\"{folder}\"") { UseShellExecute = true });
    }

    /// <inheritdoc />
    public int DeleteAll()
    {
        if (!Directory.Exists(folder))
        {
            return 0;
        }

        var removed = 0;
        string[] patterns = ["frame-*.png", "frame-*.jpg", "model-*.json", "request-*.json", "response-*.json"];
        foreach (var file in patterns.SelectMany(p => Directory.EnumerateFiles(folder, p)).ToList())
        {
            try
            {
                File.Delete(file);
                removed++;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Locked by a viewer; leave it and keep going.
            }
        }

        return removed;
    }
}
