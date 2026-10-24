using System.Text.Json;
using Anthropic;
using Anthropic.Exceptions;
using Anthropic.Models.Messages;
using Pet.Common.Reasoning;
using Pet.Common.Settings;
using Pet.Privacy;

namespace Pet.Reasoning.Providers;

/// <summary>Settings of the Anthropic provider.</summary>
public sealed record AnthropicOptions
{
    /// <summary>The default model id (no date suffix).</summary>
    public const string DefaultModel = "claude-opus-5-5";

    /// <summary>The environment variable the key comes from when none is stored in settings.</summary>
    public const string ApiKeyVariable = "ANTHROPIC_API_KEY";

    /// <summary>The API key; null or blank means "not configured". Never logged.</summary>
    public string? ApiKey { get; init; }

    /// <summary>Model id.</summary>
    public string Model { get; init; } = DefaultModel;

    /// <summary>API base URL; null uses the SDK's default endpoint.</summary>
    public string? Endpoint { get; init; }

    /// <summary>Per-request client timeout.</summary>
    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(60);

    /// <summary>Output token cap per call (thinking included).</summary>
    public int MaxTokens { get; init; } = 4096;

    /// <summary>
    /// Options from settings. The key is the DPAPI-protected one stored in settings when present, else
    /// <see cref="ApiKeyVariable"/> (<see cref="SecretStore.Resolve"/>).
    /// </summary>
    public static AnthropicOptions FromSettings(PetSettings settings) => new()
    {
        ApiKey = SecretStore.Resolve(settings.AnthropicApiKeyProtected, ApiKeyVariable).Value,
        Model = string.IsNullOrWhiteSpace(settings.AnthropicModel) ? DefaultModel : settings.AnthropicModel.Trim(),
        Endpoint = string.IsNullOrWhiteSpace(settings.AnthropicEndpoint) ? null : settings.AnthropicEndpoint.Trim(),
    };
}

/// <summary>
/// <see cref="IVisionModel"/> over the official Anthropic .NET SDK (plan section 6.1). One planning call per step (and at
/// most one verification call) with structured output (the step or verify schema), low effort, the system prompt cached,
/// and the screenshot as an image block followed by the packed context. A refusal becomes cannot_help (planning) or
/// not_yet (verifying); a reply that fails validation or hits the token limit gets one repair call. Rate limits are retried twice with back-off, server errors once. Nothing is logged: not the key,
/// not the image, not the reply.
/// </summary>
public sealed class AnthropicVisionModel : IVisionModel
{
    /// <summary>Provider name.</summary>
    public const string ProviderName = "Anthropic";

    private const int MaxRateLimitRetries = 2;
    private const int MaxServerRetries = 1;

    private readonly AnthropicOptions _options;
    private readonly AnthropicClient? _client;
    private readonly PromptBuilder _prompts = new();

    /// <summary>Creates the provider. Without a key it reports <see cref="SetupProblem"/> and never calls the network.</summary>
    public AnthropicVisionModel(AnthropicOptions options)
    {
        _options = options;
        if (!string.IsNullOrWhiteSpace(options.ApiKey))
        {
            // Retries are ours (below), so the SDK's own retry loop is off.
            _client = options.Endpoint is { } endpoint
                ? new AnthropicClient { ApiKey = options.ApiKey.Trim(), BaseUrl = endpoint, Timeout = options.Timeout, MaxRetries = 0 }
                : new AnthropicClient { ApiKey = options.ApiKey.Trim(), Timeout = options.Timeout, MaxRetries = 0 };
        }
    }

    /// <inheritdoc />
    public string Name => ProviderName;

    /// <inheritdoc />
    public bool SendsDataOffDevice => true;

    /// <summary>The model id in use.</summary>
    public string Model => _options.Model;

    /// <inheritdoc />
    public string? SetupProblem => _client is null
        ? "I need an Anthropic API key to see and plan. Add one in Settings → Provider (it is stored encrypted for your "
            + $"Windows user), or set the {AnthropicOptions.ApiKeyVariable} environment variable and restart me. "
            + "The Replay provider tries the loop offline."
        : null;

    /// <inheritdoc />
    public Task<StepResponse> PlanNextStepAsync(PlanRequest request, CancellationToken cancellationToken) =>
        AskAsync(
            new Call<StepResponse>(PromptBuilder.PlanSystemPrompt, StepSchema.AsDictionary(), ResponseParser.ParseStep, StepResponse.Declined, "step"),
            request.Image,
            _prompts.BuildPlanText(request),
            cancellationToken);

    /// <inheritdoc />
    public Task<VerifyResponse> VerifyAsync(VerifyRequest request, CancellationToken cancellationToken) =>
        AskAsync(
            new Call<VerifyResponse>(
                PromptBuilder.VerifySystemPrompt,
                VerifySchema.AsDictionary(),
                ResponseParser.ParseVerify,
                // A refused verification is not a verdict: keep waiting, and say why.
                refusal => new VerifyResponse { Outcome = VerifyOutcome.NotYet, Explanation = refusal },
                "verify"),
            request.Image,
            _prompts.BuildVerifyText(request),
            cancellationToken);

    /// <summary>One structured call with the image and <paramref name="text"/>; a reply that fails validation gets one repair call.</summary>
    private async Task<T> AskAsync<T>(Call<T> call, ModelImage image, string text, CancellationToken cancellationToken)
        where T : class
    {
        var first = await SendAsync(call.System, call.Schema, [image], [text], cancellationToken);
        if (first.Refusal is { } refused)
        {
            return call.Refused(refused);
        }

        var parsed = first.Truncated
            ? new ParseResult<T>(null, "the reply was cut off at the token limit; answer with a shorter JSON object")
            : call.Parse(first.Text);
        if (parsed.Ok)
        {
            return parsed.Value!;
        }

        var repairText = PromptBuilder.BuildRepairText(parsed.Error!, first.Text);
        var second = await SendAsync(call.System, call.Schema, [image], [text, repairText], cancellationToken);
        if (second.Refusal is { } refusedAgain)
        {
            return call.Refused(refusedAgain);
        }

        var repaired = second.Truncated
            ? new ParseResult<T>(null, "the reply was cut off at the token limit")
            : call.Parse(second.Text);
        return repaired.Ok
            ? repaired.Value!
            : throw new VisionModelException(VisionModelError.Malformed, $"The model's answer did not fit the {call.Format} format ({repaired.Error}).");
    }

    /// <inheritdoc />
    public async Task<ClarifyResponse> ResolveAmbiguityAsync(ClarifyRequest request, CancellationToken cancellationToken)
    {
        var reply = await SendAsync(
            PromptBuilder.ClarifySystemPrompt,
            ClarifySchema.AsDictionary(),
            request.Crop is { } crop ? [request.Image, crop] : [request.Image],
            [_prompts.BuildClarifyText(request)],
            cancellationToken);
        if (reply.Refusal is not null)
        {
            return new ClarifyResponse { Question = request.Instruction, Options = [.. request.Candidates.Select(c => c.Label)] };
        }

        var parsed = reply.Truncated
            ? new ParseResult<ClarifyResponse>(null, "the reply was cut off at the token limit")
            : ResponseParser.ParseClarify(reply.Text);
        return parsed.Ok
            ? parsed.Value!
            : throw new VisionModelException(VisionModelError.Malformed, $"The model's answer did not fit the clarify format ({parsed.Error}).");
    }

    private async Task<Reply> SendAsync(
        string system,
        Dictionary<string, JsonElement> schema,
        IReadOnlyList<ModelImage> images,
        IReadOnlyList<string> texts,
        CancellationToken cancellationToken)
    {
        var client = _client ?? throw new VisionModelException(VisionModelError.NotConfigured, SetupProblem!);
        var content = new List<ContentBlockParam>(images.Count + texts.Count);
        content.AddRange(images.Select(image => (ContentBlockParam)new ImageBlockParam
        {
            Source = new Base64ImageSource { Data = Convert.ToBase64String(image.Bytes), MediaType = image.MediaType },
        }));
        content.AddRange(texts.Select(t => (ContentBlockParam)new TextBlockParam { Text = t }));

        var parameters = new MessageCreateParams
        {
            Model = _options.Model,
            MaxTokens = _options.MaxTokens,
            System = new List<TextBlockParam> { new() { Text = system, CacheControl = new CacheControlEphemeral() } },
            OutputConfig = new OutputConfig { Effort = Effort.Low, Format = new JsonOutputFormat { Schema = schema } },
            Messages = [new UserMessageParam { Content = content }],
        };

        var rateLimited = 0;
        var serverErrors = 0;
        while (true)
        {
            try
            {
                var response = await client.Messages.Create(parameters, cancellationToken).ConfigureAwait(false);
                return Interpret(response);
            }
            catch (AnthropicRateLimitException) when (rateLimited < MaxRateLimitRetries)
            {
                rateLimited++;
                await Task.Delay(TimeSpan.FromSeconds(2 * rateLimited * rateLimited), cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (IsTransient(ex) && serverErrors < MaxServerRetries)
            {
                serverErrors++;
                await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken).ConfigureAwait(false);
            }
            catch (AnthropicRateLimitException ex)
            {
                throw new VisionModelException(VisionModelError.RateLimited, "Anthropic is rate limiting requests right now. Try again in a minute.", ex);
            }
            catch (AnthropicUnauthorizedException ex)
            {
                throw new VisionModelException(VisionModelError.NotConfigured, $"Anthropic rejected the API key. Check {AnthropicOptions.ApiKeyVariable}.", ex);
            }
            catch (AnthropicForbiddenException ex)
            {
                throw new VisionModelException(VisionModelError.NotConfigured, "This API key may not use the configured model.", ex);
            }
            catch (Exception ex) when (IsTransient(ex))
            {
                throw new VisionModelException(VisionModelError.Unavailable, "I can't reach Anthropic right now. Check the connection and try again.", ex);
            }
            catch (AnthropicApiException ex)
            {
                throw new VisionModelException(VisionModelError.Failed, $"The model call failed: {Shorten(ex.Message)}", ex);
            }
            catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
            {
                throw new VisionModelException(VisionModelError.Unavailable, "The model took too long to answer.", ex);
            }
        }
    }

    private static bool IsTransient(Exception ex) => ex is Anthropic5xxException or AnthropicIOException;

    private static Reply Interpret(Message response)
    {
        var text = string.Concat(response.Content.Select(b => b.TryPickText(out TextBlock? t) ? t.Text : string.Empty));
        string? stopReason = response.StopReason?.Raw();
        if (stopReason == "refusal")
        {
            var explanation = response.StopDetails?.Explanation;
            return new Reply(text, Truncated: false, string.IsNullOrWhiteSpace(explanation)
                ? "I can't help with that one."
                : $"I can't help with that one: {explanation}");
        }

        return new Reply(text, Truncated: stopReason == "max_tokens", Refusal: null);
    }

    private static string Shorten(string message) => message.Length <= 200 ? message : message[..199] + "…";

    private sealed record Reply(string Text, bool Truncated, string? Refusal);

    /// <summary>What one kind of structured call needs: prompt, schema, parser, refusal mapping and a name for errors.</summary>
    private sealed record Call<T>(
        string System,
        Dictionary<string, JsonElement> Schema,
        Func<string?, ParseResult<T>> Parse,
        Func<string, T> Refused,
        string Format)
        where T : class;
}
