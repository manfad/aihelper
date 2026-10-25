using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pet.Common.Reasoning;

namespace Pet.App.ViewModels;

/// <summary>One line in the chat card: who said it and what, with Copy on the pet's lines.</summary>
public sealed partial class ChatLineItem : ObservableObject
{
    private readonly Func<string, Task<bool>> _copy;

    /// <summary>Creates the line.</summary>
    public ChatLineItem(ChatRole role, string text, Func<string, Task<bool>> copy)
    {
        Role = role;
        Text = text;
        _copy = copy;
    }

    /// <summary>Who said it.</summary>
    public ChatRole Role { get; }

    /// <summary>True for the pet's lines (left, with Copy); the person's lines sit right in a tinted bubble.</summary>
    public bool IsPet => Role == ChatRole.Pet;

    /// <summary>What was said.</summary>
    public string Text { get; }

    [RelayCommand]
    private Task Copy() => _copy(Text);
}

/// <summary>
/// The chat card beside the step card: the conversation (oldest first), "Thinking…" while the pet answers, and New chat.
/// Hidden while a guidance session or a debug scan shows its own card. It holds what is shown; <see cref="ShellViewModel"/>
/// does the asking.
/// </summary>
public sealed partial class ChatCardViewModel : ObservableObject
{
    private readonly Action _newChat;

    /// <summary>Creates the card; <paramref name="newChat"/> forgets the conversation.</summary>
    public ChatCardViewModel(Action newChat)
    {
        _newChat = newChat;
        Lines.CollectionChanged += (_, _) => OnPropertyChanged(nameof(IsVisible));
    }

    /// <summary>The conversation, oldest first.</summary>
    public ObservableCollection<ChatLineItem> Lines { get; } = [];

    /// <summary>True while the pet is answering.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsVisible))]
    private bool _isThinking;

    /// <summary>True while something else owns the bubble (a guidance session, a debug scan).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsVisible))]
    private bool _isSuppressed;

    /// <summary>Shown when there is a conversation (or an answer on its way) and nothing else owns the bubble.</summary>
    public bool IsVisible => (Lines.Count > 0 || IsThinking) && !IsSuppressed;

    [RelayCommand]
    private void NewChat() => _newChat();
}
