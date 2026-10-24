using System.Collections.ObjectModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.Input;
using Pet.Common.Reasoning;
using Pet.Common.Text;

namespace Pet.App.ViewModels;

/// <summary>
/// Copy chips: a link, command, path or text to type found in the step's words (<see cref="CopyableText"/>) is offered as
/// a "Copy …" chip beside the card. This is the only place that touches the clipboard.
/// </summary>
public sealed partial class ShellViewModel
{
    private static readonly TimeSpan CopiedShownFor = TimeSpan.FromSeconds(1.5);
    private static readonly TimeSpan ClipboardRetryAfter = TimeSpan.FromMilliseconds(100);
    private const string TypeActionPrefix = "type:";
    private DispatcherTimer? _copiedTimer;

    /// <summary>The chips for the step on the card; empty when it has nothing worth copying.</summary>
    public ObservableCollection<CopyChip> CopyChips { get; } = [];

    /// <summary>True when there are copy chips to show.</summary>
    public bool HasCopyChips => CopyChips.Count > 0;

    /// <summary>Rebuilds the chips from what the step says (its instruction, the text to type, the expected result).</summary>
    private void SetCopyChips(StepResponse step)
    {
        // The finder reads a "type:" prefix as the payload of a type action, so a typed text arrives in that form.
        var detail = step.ActionDetail;
        if (step.Action == StepAction.Type && !string.IsNullOrWhiteSpace(detail) && !detail.TrimStart().StartsWith(TypeActionPrefix, StringComparison.OrdinalIgnoreCase))
        {
            detail = TypeActionPrefix + detail;
        }

        ClearCopyChips();
        foreach (var snippet in CopyableText.Find(step.Instruction, detail, step.Expected.Description))
        {
            CopyChips.Add(new CopyChip(snippet.Label, snippet.Value));
        }

        NotifyCopyChipsChanged();
    }

    private void NotifyCopyChipsChanged()
    {
        OnPropertyChanged(nameof(HasCopyChips));
        CopyFirstChipCommand.NotifyCanExecuteChanged();
    }

    private void ClearCopyChips()
    {
        _copiedTimer?.Stop();
        CopyChips.Clear();
        NotifyCopyChipsChanged();
    }

    /// <summary>Copies the first chip (Ctrl+C in the bubble when no text is selected).</summary>
    [RelayCommand(CanExecute = nameof(HasCopyChips))]
    private Task CopyFirstChipAsync() => CopyAsync(CopyChips.FirstOrDefault());

    /// <summary>Puts the chip's value on the clipboard and shows "Copied" on it for a moment.</summary>
    [RelayCommand]
    private async Task CopyAsync(CopyChip? chip)
    {
        if (chip is null)
        {
            return;
        }

        if (!await TrySetClipboardAsync(chip.Value))
        {
            ShowNotice("Couldn't copy: another app is using the clipboard. Try again.");
            return;
        }

        foreach (var other in CopyChips)
        {
            other.IsCopied = false;
        }

        chip.IsCopied = true;
        _copiedTimer ??= CreateCopiedTimer();
        _copiedTimer.Stop();
        _copiedTimer.Start();
    }

    private DispatcherTimer CreateCopiedTimer()
    {
        var timer = new DispatcherTimer { Interval = CopiedShownFor };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            foreach (var chip in CopyChips)
            {
                chip.IsCopied = false;
            }
        };
        return timer;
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
