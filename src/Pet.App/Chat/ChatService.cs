using System.Globalization;
using Pet.Common.Reasoning;
using Pet.Privacy;

namespace Pet.App.Chat;

/// <summary>
/// Text chat with the provider in use, when it can chat (<see cref="IChatModel"/>) and is set up. Each call carries the
/// recent turns of <see cref="ChatHistory"/> and the new message, never a screenshot, and is appended to the audit log
/// like every other upload (purpose "chat", no images, never content). A successful exchange is added to the history.
/// </summary>
/// <param name="provider">The provider in use (read at every call; a switch in Settings applies to the next message).</param>
/// <param name="audit">The audit log.</param>
/// <param name="history">The conversation.</param>
public sealed class ChatService(Func<IVisionModel> provider, AuditLog audit, ChatHistory history)
{
    /// <summary>The conversation.</summary>
    public ChatHistory History => history;

    /// <summary>True when the provider in use can chat and is set up; otherwise typing starts screen guidance directly.</summary>
    public bool IsAvailable => provider() is IChatModel and IVisionModel { SetupProblem: null };

    /// <summary>Answers <paramref name="message"/>.</summary>
    /// <exception cref="VisionModelException">The provider failed, or cannot chat.</exception>
    public async Task<ChatReply> AskAsync(string message, CancellationToken cancellationToken)
    {
        var model = provider();
        if (model is not IChatModel chat)
        {
            throw new VisionModelException(VisionModelError.NotConfigured, $"{model.Name} can't chat.");
        }

        var request = new ChatRequest
        {
            History = history.ForModel(),
            Message = message,
            Locale = CultureInfo.CurrentUICulture.Name is { Length: > 0 } locale ? locale : "en-US",
            Now = DateTimeOffset.Now,
        };
        var outcome = "ok";
        try
        {
            var reply = await chat.ChatAsync(request, cancellationToken);
            history.Add(message, reply.Text);
            return reply;
        }
        catch (VisionModelException ex)
        {
            outcome = ex.Error.ToString();
            throw;
        }
        catch (OperationCanceledException)
        {
            outcome = "cancelled";
            throw;
        }
        finally
        {
            var usage = model.LastUsage;
            if (usage is not { Requests: 0 })
            {
                audit.Append(new AuditEntry
                {
                    Time = DateTimeOffset.UtcNow,
                    Provider = model.Name,
                    OffDevice = model.SendsDataOffDevice,
                    Endpoint = model.Endpoint,
                    Model = usage?.Model,
                    FellBack = usage?.FellBack ?? false,
                    Purpose = "chat",
                    Scope = "none",
                    Requests = usage?.Requests,
                    Outcome = outcome,
                });
            }
        }
    }
}
