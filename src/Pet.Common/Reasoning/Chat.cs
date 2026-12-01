namespace Pet.Common.Reasoning;

/// <summary>Who said a chat line.</summary>
public enum ChatRole
{
    /// <summary>The person.</summary>
    Person,

    /// <summary>The pet (the model's reply).</summary>
    Pet,
}

/// <summary>One line of the chat.</summary>
/// <param name="Role">Who said it.</param>
/// <param name="Text">What was said.</param>
public sealed record ChatTurn(ChatRole Role, string Text);

/// <summary>What the pet does besides answering.</summary>
public enum ChatAction
{
    /// <summary>Just the answer.</summary>
    None,

    /// <summary>Hand over to screen guidance with <see cref="ChatReply.Argument"/> as the task.</summary>
    Guide,

    /// <summary>Play music: <see cref="ChatReply.Argument"/> is the search.</summary>
    PlayMusic,
}

/// <summary>A chat call: the earlier turns (oldest first, starting with the person), the new message and the context.</summary>
public sealed record ChatRequest
{
    /// <summary>Earlier turns, alternating person and pet, oldest first.</summary>
    public IReadOnlyList<ChatTurn> History { get; init; } = [];

    /// <summary>What the person just typed.</summary>
    public string Message { get; init; } = string.Empty;

    /// <summary>The person's UI locale (for example en-MY).</summary>
    public string Locale { get; init; } = "en-US";

    /// <summary>The local time when they asked.</summary>
    public DateTimeOffset Now { get; init; }
}

/// <summary>The pet's chat reply, validated.</summary>
public sealed record ChatReply
{
    /// <summary>The answer shown in the chat (plain text).</summary>
    public string Text { get; init; } = string.Empty;

    /// <summary>What to do besides answering.</summary>
    public ChatAction Action { get; init; }

    /// <summary>The task to guide or the music to search; empty for <see cref="ChatAction.None"/>.</summary>
    public string Argument { get; init; } = string.Empty;
}

/// <summary>
/// A provider that can also hold a plain text conversation (no screenshot, no screen model). Providers implement it beside
/// <see cref="IVisionModel"/>; the shell asks the provider in use whether it is one, and starts screen guidance directly
/// when it is not.
/// </summary>
public interface IChatModel
{
    /// <summary>Answers <paramref name="request"/>, possibly handing over to guidance or music.</summary>
    /// <exception cref="VisionModelException">The provider failed.</exception>
    Task<ChatReply> ChatAsync(ChatRequest request, CancellationToken cancellationToken);
}
