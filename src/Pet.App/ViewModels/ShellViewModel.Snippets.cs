using System.Collections.ObjectModel;
using System.Runtime.InteropServices;
using System.Windows;
using CommunityToolkit.Mvvm.Input;
using Pet.Common.Reasoning;
using Pet.Common.Text;
using Pet.Engine;

namespace Pet.App.ViewModels;

/// <summary>
/// Snippet blocks: a link, command, path or text to type found in the step's words (<see cref="CopyableText"/>) is shown
/// under the step card as a code block with icon buttons (which buttons: <see cref="SnippetBlocks"/>). This is the only
/// place that touches the clipboard. Run never runs anything: it offers the command to the engine, which shows the
/// approval card (or, with actions off, the bubble says how to turn them on).
/// </summary>
public sealed partial class ShellViewModel
{
    private static readonly TimeSpan ClipboardRetryAfter = TimeSpan.FromMilliseconds(100);
    private const string TypeActionPrefix = "type:";
    private const string ActionsSection = "Actions";
    private const string RunWhy = "You asked to run the command from this step";

    /// <summary>The blocks for the step on the card (at most <see cref="SnippetBlocks.MaxBlocks"/>); empty when it has nothing worth copying.</summary>
    public ObservableCollection<SnippetBlockItem> Snippets { get; } = [];

    /// <summary>True when there are snippet blocks to show.</summary>
    public bool HasSnippets => Snippets.Count > 0;

    /// <summary>Rebuilds the blocks from what the step says (its instruction, the text to type, the expected result).</summary>
    private void SetSnippets(StepResponse step)
    {
        // The finder reads a "type:" prefix as the payload of a type action, so a typed text arrives in that form.
        var detail = step.ActionDetail;
        if (step.Action == StepAction.Type && !string.IsNullOrWhiteSpace(detail) && !detail.TrimStart().StartsWith(TypeActionPrefix, StringComparison.OrdinalIgnoreCase))
        {
            detail = TypeActionPrefix + detail;
        }

        Snippets.Clear();
        var verbs = new SnippetVerbs(CopyToClipboardAsync, command => OfferRun(command, step.Expected), OpenLink, OpenPathAsync);
        foreach (var snippet in CopyableText.Find(step.Instruction, detail, step.Expected.Description).Take(SnippetBlocks.MaxBlocks))
        {
            Snippets.Add(SnippetBlocks.Create(snippet, verbs));
        }

        NotifySnippetsChanged();
    }

    private void ClearSnippets()
    {
        Snippets.Clear();
        NotifySnippetsChanged();
    }

    private void NotifySnippetsChanged()
    {
        OnPropertyChanged(nameof(HasSnippets));
        CopyFirstSnippetCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Copies the first snippet (Ctrl+C in the bubble when no text is selected); its Copy icon shows the check mark.</summary>
    [RelayCommand(CanExecute = nameof(HasSnippets))]
    private Task CopyFirstSnippetAsync() => Snippets.FirstOrDefault()?.Copy.Command.ExecuteAsync(null) ?? Task.CompletedTask;

    private async Task<bool> CopyToClipboardAsync(string text)
    {
        if (await TrySetClipboardAsync(text))
        {
            return true;
        }

        ShowNotice("Couldn't copy: another app is using the clipboard. Try again.");
        return false;
    }

    /// <summary>
    /// Run on a command block: with actions on, the command goes to the engine as a proposal and the approval card shows
    /// it (the policy's verdict, the exact text, Allow / Deny); with actions off, a notice and an "Open Settings" chip.
    /// </summary>
    private void OfferRun(string command, ExpectedResult expected)
    {
        if (!_settings.Current.Actions.ActionsEnabled)
        {
            ShowFeedback("Turn on Actions in Settings to let the pet run commands", null);
            ShowChoices(("Open Settings", () =>
            {
                ClearFeedbackLine();
                OpenSettingsAt(ActionsSection);
            }));
            return;
        }

        if (SessionState is not (SessionState.Waiting or SessionState.Proposing))
        {
            ShowNotice("The pet is busy with this step. Try Run again once the step is shown.");
            return;
        }

        var proposal = new ActionProposal
        {
            Kind = ActionKind.Run,
            Command = command,
            Risk = ActionRisk.Medium,
            Why = RunWhy,
            Expected = expected,
        };
        _engine.OfferAction(proposal, "snippet");
    }

    private void OpenLink(string url)
    {
        if (ShellOpen.Link(url) is { } problem)
        {
            ShowNotice(problem);
        }
    }

    private async Task OpenPathAsync(string path)
    {
        if (await ShellOpen.PathAsync(path) is { } problem)
        {
            ShowNotice(problem);
        }
    }

    /// <summary>Another app can hold the clipboard open for a moment; try once more after 100 ms before giving up.</summary>
    private static async Task<bool> TrySetClipboardAsync(string text)
    {
        for (var attempt = 0; attempt < 2; attempt++)
        {
            try
            {
                Clipboard.SetText(text);
                return true;
            }
            catch (COMException)
            {
                if (attempt == 0)
                {
                    await Task.Delay(ClipboardRetryAfter);
                }
            }
        }

        return false;
    }
}
