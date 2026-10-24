using Pet.App.Views.Controls;
using Pet.Common.Text;

namespace Pet.App.ViewModels;

/// <summary>One snippet block under the step card: the text, its Copy button (also used by Ctrl+C) and every button in order.</summary>
/// <param name="Text">The snippet, exactly as it is copied.</param>
/// <param name="Copy">The block's Copy button.</param>
/// <param name="Actions">The buttons at the block's right edge, Copy first.</param>
public sealed record SnippetBlockItem(string Text, SnippetAction Copy, IReadOnlyList<SnippetAction> Actions);

/// <summary>What snippet buttons can do, supplied by the shell view model (which owns the clipboard, notices and the engine).</summary>
/// <param name="Copy">Puts the text on the clipboard; true when it landed there.</param>
/// <param name="Run">Offers the command to the pet's approval card (never runs it).</param>
/// <param name="OpenLink">Opens the link in the default browser.</param>
/// <param name="OpenPath">Shows the path in Explorer.</param>
public sealed record SnippetVerbs(Func<string, Task<bool>> Copy, Action<string> Run, Action<string> OpenLink, Func<string, Task> OpenPath);

/// <summary>
/// The one place that decides which buttons a snippet gets, by its kind: a command gets Copy and Run, a link and a path
/// Copy and Open, text to type only Copy. The snippet block control and the finder (<see cref="CopyableText"/>) know
/// nothing of this.
/// </summary>
public static class SnippetBlocks
{
    /// <summary>Most blocks under the card (the finder's first ones, in its order).</summary>
    public const int MaxBlocks = 4;

    /// <summary>The block for <paramref name="snippet"/>, its buttons doing their work through <paramref name="verbs"/>.</summary>
    public static SnippetBlockItem Create(CopySnippet snippet, SnippetVerbs verbs)
    {
        var value = snippet.Value;
        var copy = new SnippetAction(snippet.Label, "Copy", Icons.Copy, () => verbs.Copy(value));
        IReadOnlyList<SnippetAction> actions = snippet.Kind switch
        {
            CopySnippetKind.Command => [copy, new SnippetAction("Run command", "Run (you approve it first)", Icons.Run, NoMark(() => verbs.Run(value)))],
            CopySnippetKind.Url => [copy, new SnippetAction("Open link", "Open in your browser", Icons.Open, NoMark(() => verbs.OpenLink(value)))],
            CopySnippetKind.Path => [copy, OpenPath(value, verbs)],
            _ => [copy],
        };
        return new SnippetBlockItem(value, copy, actions);
    }

    private static SnippetAction OpenPath(string path, SnippetVerbs verbs)
    {
        var missing = ShellOpen.IsMissingLocally(path);
        return new SnippetAction(
            "Open in Explorer",
            missing ? "This path doesn't exist on this computer" : "Show in Explorer",
            Icons.Open,
            async () =>
            {
                await verbs.OpenPath(path);
                return false;
            },
            isAvailable: !missing);
    }

    /// <summary>Work that shows no check mark afterwards (the browser, Explorer or the approval card is the feedback).</summary>
    private static Func<Task<bool>> NoMark(Action work) => () =>
    {
        work();
        return Task.FromResult(false);
    };
}
