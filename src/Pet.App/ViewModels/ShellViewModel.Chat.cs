using Pet.App.Chat;
using Pet.Common.Reasoning;
using Pet.Engine;

namespace Pet.App.ViewModels;

/// <summary>
/// Chat first: with no guidance session running, what the person types goes to the provider as a text-only chat (no
/// screenshot). The pet answers in the chat card, or hands over: to screen guidance (the reply's task starts a session,
/// and capture starts only then) or to music (<c>/play</c>). <c>/new</c> or New chat forgets the conversation; a
/// provider that cannot chat (Replay) or is not set up starts guidance directly, as before.
/// </summary>
public sealed partial class ShellViewModel
{
    private const string NewChatCommandText = "/new";

    private ChatService _chat = null!;
    private CancellationTokenSource? _chatCall;

    /// <summary>The chat card (beside the step card, never inside it).</summary>
    public ChatCardViewModel Chat { get; private set; } = null!;

    /// <summary>True while the pet is answering a chat message: the pet thinks and the header says so.</summary>
    public bool IsChatting => Chat.IsThinking;

    private void AttachChat(ChatService chat)
    {
        _chat = chat;
        Chat = new ChatCardViewModel(NewChat);
        foreach (var turn in chat.History.Turns)
        {
            Chat.Lines.Add(new ChatLineItem(turn.Role, turn.Text, CopyToClipboardAsync));
        }

        Chat.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ChatCardViewModel.IsThinking))
            {
                OnPropertyChanged(nameof(IsChatting));
                OnPropertyChanged(nameof(StateLabel));
            }
        };
    }

    /// <summary>The chat card steps aside while a session or a scan shows its own card.</summary>
    private void SyncChatCard() => Chat.IsSuppressed = SessionState.IsSessionLive() || IsScanning;

    /// <summary>
    /// Sends <paramref name="text"/> to the chat when the provider can chat; false when it cannot (the caller starts
    /// guidance instead). <c>/new</c> starts a new chat.
    /// </summary>
    private bool TryChat(string text)
    {
        if (text.Equals(NewChatCommandText, StringComparison.OrdinalIgnoreCase))
        {
            NewChat();
            return true;
        }

        if (!_chat.IsAvailable)
        {
            return false;
        }

        if (Chat.IsThinking)
        {
            // The text stays in the box for after the answer.
            ShowFeedbackLine("One moment, I'm still answering.", FeedbackLength.Brief);
            return false;
        }

        _ = ChatAsync(text);
        return true;
    }

    private async Task ChatAsync(string text)
    {
        ClearStep();
        LastAsk = string.Empty;
        Reply = string.Empty;
        Chat.Lines.Add(new ChatLineItem(ChatRole.Person, text, CopyToClipboardAsync));
        Chat.IsThinking = true;
        _chatCall = new CancellationTokenSource();
        ChatReply reply;
        try
        {
            reply = await _chat.AskAsync(text, _chatCall.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (VisionModelException ex)
        {
            ShowFeedbackLine($"I couldn't answer: {ex.Message}", FeedbackLength.Long);
            return;
        }
        finally
        {
            Chat.IsThinking = false;
            _chatCall?.Dispose();
            _chatCall = null;
        }

        Chat.Lines.Add(new ChatLineItem(ChatRole.Pet, reply.Text, CopyToClipboardAsync));
        switch (reply.Action)
        {
            case ChatAction.Guide:
                BeginTask(reply.Argument);
                break;
            case ChatAction.PlayMusic:
                TryMusicCommand($"{PlayCommand} {reply.Argument}");
                break;
        }
    }

    private void NewChat()
    {
        _chatCall?.Cancel();
        _chat.History.Clear();
        Chat.Lines.Clear();
        ClearStep();
        LastAsk = string.Empty;
        Reply = string.Empty;
    }
}
