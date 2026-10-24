using System.Text.Json;

namespace Pet.Common.Settings;

/// <summary>Settings before and after one <see cref="SettingsStore.Update"/>.</summary>
/// <param name="previous">The settings before the change.</param>
/// <param name="current">The settings after the change.</param>
public sealed class SettingsChangedEventArgs(PetSettings previous, PetSettings current) : EventArgs
{
    /// <summary>The settings before the change.</summary>
    public PetSettings Previous { get; } = previous;

    /// <summary>The settings after the change.</summary>
    public PetSettings Current { get; } = current;
}

/// <summary>
/// Holds the current <see cref="PetSettings"/> and persists them as JSON. A missing or corrupt file
/// yields defaults; saving never throws (a failed save only loses the latest change).
/// Not thread-safe: use it from one thread.
/// </summary>
public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,

        // Enums as names (per-pack options such as "BlinkRate": "Fast"); numbers are still read.
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
    };

    /// <summary>Creates a store backed by <paramref name="path"/>. Call <see cref="Load"/> to read it.</summary>
    public SettingsStore(string path) => FilePath = path;

    /// <summary>The JSON file this store reads and writes.</summary>
    public string FilePath { get; }

    /// <summary>The settings as last loaded or updated.</summary>
    public PetSettings Current { get; private set; } = new();

    /// <summary><c>%LOCALAPPDATA%\aihelper\config.json</c>.</summary>
    public static string DefaultPath =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "aihelper",
            "config.json");

    /// <summary>Reads the settings file into <see cref="Current"/>, falling back to defaults when it is missing or unreadable.</summary>
    public PetSettings Load()
    {
        Current = Read();
        return Current;
    }

    /// <summary>Raised after <see cref="Update"/> changed <see cref="Current"/> (on the thread that called it).</summary>
    public event EventHandler<SettingsChangedEventArgs>? Changed;

    /// <summary>Applies <paramref name="change"/> to <see cref="Current"/>, saves the result and raises <see cref="Changed"/>.</summary>
    public void Update(Func<PetSettings, PetSettings> change)
    {
        var previous = Current;
        Current = change(Current);
        if (Current == previous)
        {
            return;
        }

        Save(Current);
        Changed?.Invoke(this, new SettingsChangedEventArgs(previous, Current));
    }

    private PetSettings Read()
    {
        try
        {
            if (!File.Exists(FilePath))
            {
                return new PetSettings();
            }

            var json = File.ReadAllText(FilePath);
            return JsonSerializer.Deserialize<PetSettings>(json, JsonOptions) ?? new PetSettings();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return new PetSettings();
        }
    }

    private void Save(PetSettings settings)
    {
        try
        {
            var folder = Path.GetDirectoryName(FilePath);
            if (!string.IsNullOrEmpty(folder))
            {
                Directory.CreateDirectory(folder);
            }

            var temp = FilePath + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(settings, JsonOptions));
            File.Move(temp, FilePath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Persisting settings is best effort; never crash the shell over it.
        }
    }
}
