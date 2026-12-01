using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Pet.Common.Reasoning;

namespace Pet.App.Chat;

/// <summary>
/// The conversation, kept until the person starts a new chat: the last <see cref="MaxKept"/> turns in
/// <c>%LOCALAPPDATA%\aihelper\chat.json</c> (local only, written after every exchange), and the last
/// <see cref="MaxSent"/> of them sent with each chat call so a long chat stays cheap. UI thread only.
/// </summary>
public sealed class ChatHistory
{
    /// <summary>Turns kept on disk.</summary>
    public const int MaxKept = 60;

    /// <summary>Turns sent with each call.</summary>
    public const int MaxSent = 20;

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly string _path;
    private readonly List<ChatTurn> _turns;

    private ChatHistory(string path, List<ChatTurn> turns)
    {
        _path = path;
        _turns = turns;
    }

    /// <summary>Where the app keeps the conversation.</summary>
    public static string DefaultPath { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "aihelper", "chat.json");

    /// <summary>Every kept turn, oldest first.</summary>
    public IReadOnlyList<ChatTurn> Turns => _turns;

    /// <summary>Reads the conversation from <paramref name="path"/>; a missing or unreadable file is an empty chat.</summary>
    public static ChatHistory Load(string path)
    {
        try
        {
            var turns = File.Exists(path) ? JsonSerializer.Deserialize<List<ChatTurn>>(File.ReadAllText(path), Options) : null;
            return new ChatHistory(path, turns?.Where(t => !string.IsNullOrWhiteSpace(t.Text)).ToList() ?? []);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return new ChatHistory(path, []);
        }
    }

    /// <summary>Adds one exchange and saves.</summary>
    public void Add(string message, string reply)
    {
        _turns.Add(new ChatTurn(ChatRole.Person, message));
        _turns.Add(new ChatTurn(ChatRole.Pet, reply));
        if (_turns.Count > MaxKept)
        {
            _turns.RemoveRange(0, _turns.Count - MaxKept);
        }

        Save();
    }

    /// <summary>Forgets the conversation, on disk too.</summary>
    public void Clear()
    {
        _turns.Clear();
        try
        {
            File.Delete(_path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Rewritten empty on the next exchange.
        }
    }

    /// <summary>
    /// The turns to send: the last <see cref="MaxSent"/>, starting with the person and alternating (the API wants turns to
    /// alternate, and a trimmed window could start with the pet).
    /// </summary>
    public IReadOnlyList<ChatTurn> ForModel()
    {
        var recent = _turns.Skip(Math.Max(0, _turns.Count - MaxSent)).SkipWhile(t => t.Role != ChatRole.Person);
        var result = new List<ChatTurn>();
        foreach (var turn in recent)
        {
            if (result.Count > 0 && result[^1].Role == turn.Role)
            {
                result[^1] = turn;
            }
            else
            {
                result.Add(turn);
            }
        }

        // The new message follows as the person's turn, so the window ends with the pet.
        if (result.Count > 0 && result[^1].Role == ChatRole.Person)
        {
            result.RemoveAt(result.Count - 1);
        }

        return result;
    }

    private void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllText(_path, JsonSerializer.Serialize(_turns, Options));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The chat still works; it just won't survive a restart.
        }
    }
}
