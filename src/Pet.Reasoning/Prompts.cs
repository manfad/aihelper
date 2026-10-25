using System.Text;
using System.Text.RegularExpressions;

namespace Pet.Reasoning;

/// <summary>
/// The prompt texts, read from <c>docs/PROMPTS.md</c>, which is embedded in this assembly. Each prompt is a fenced block
/// whose info string is <c>prompt:&lt;id&gt;</c>. Reading the document itself keeps the docs and the code from drifting.
/// </summary>
public static partial class Prompts
{
    /// <summary>Manifest name of the embedded document.</summary>
    public const string ResourceName = "Pet.Reasoning.PROMPTS.md";

    private static readonly Lazy<IReadOnlyDictionary<string, string>> Blocks = new(Load);

    /// <summary>The planning system prompt.</summary>
    public static string System => Get("system");

    /// <summary>The planning user-turn template.</summary>
    public static string UserTemplate => Get("user");

    /// <summary>The repair-turn template.</summary>
    public static string RepairTemplate => Get("repair");

    /// <summary>The verification system prompt.</summary>
    public static string VerifySystem => Get("verify-system");

    /// <summary>The verification user-turn template.</summary>
    public static string VerifyUserTemplate => Get("verify-user");

    /// <summary>The clarifying system prompt.</summary>
    public static string ClarifySystem => Get("clarify-system");

    /// <summary>The clarifying user-turn template.</summary>
    public static string ClarifyUserTemplate => Get("clarify-user");

    /// <summary>What the second image of a clarifying call is (the close-up around the candidates).</summary>
    public static string ClarifyCropNote => Get("clarify-crop-note");

    /// <summary>Said instead of <see cref="ClarifyCropNote"/> when no close-up could be taken.</summary>
    public static string ClarifyNoCropNote => Get("clarify-no-crop-note");

    /// <summary>Added to a verification call whose image is a close-up of a dialog.</summary>
    public static string VerifyDialogNote => Get("verify-dialog-note");

    /// <summary>Appended to the system prompt when a server cannot take the schema as structured output.</summary>
    public static string SchemaInPrompt => Get("schema-in-prompt");

    /// <summary>The chat system prompt.</summary>
    public static string ChatSystem => Get("chat-system");

    /// <summary>The context line sent with each chat message.</summary>
    public static string ChatContextTemplate => Get("chat-context");

    /// <summary>The block tagged <c>prompt:<paramref name="id"/></c>.</summary>
    /// <exception cref="InvalidOperationException">The document has no such block (a build or docs mistake).</exception>
    public static string Get(string id) =>
        Blocks.Value.TryGetValue(id, out var text)
            ? text
            : throw new InvalidOperationException($"docs/PROMPTS.md has no ```prompt:{id} block.");

    /// <summary>Replaces each <c>{{name}}</c> in <paramref name="template"/> once, in a single pass.</summary>
    public static string Fill(string template, IReadOnlyDictionary<string, string> values) =>
        Placeholder().Replace(template, m => values.TryGetValue(m.Groups[1].Value, out var value) ? value : m.Value);

    private static Dictionary<string, string> Load()
    {
        using var stream = typeof(Prompts).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"Embedded resource {ResourceName} is missing.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        var blocks = new Dictionary<string, string>(StringComparer.Ordinal);
        string? id = null;
        var body = new StringBuilder();
        while (reader.ReadLine() is { } line)
        {
            if (id is null)
            {
                if (line.StartsWith("```prompt:", StringComparison.Ordinal))
                {
                    id = line["```prompt:".Length..].Trim();
                    body.Clear();
                }

                continue;
            }

            if (line.TrimEnd() == "```")
            {
                blocks[id] = body.ToString().TrimEnd('\n');
                id = null;
                continue;
            }

            body.Append(line).Append('\n');
        }

        return blocks;
    }

    [GeneratedRegex(@"\{\{([a-z_]+)\}\}", RegexOptions.CultureInvariant)]
    private static partial Regex Placeholder();
}
