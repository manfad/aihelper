using System.Text.Json;
using Anthropic;
using Anthropic.Exceptions;
using Anthropic.Models.Beta.Messages;
using Pet.Common.Reasoning;
using Pet.Common.Settings;
using Pet.Privacy;

namespace Pet.Reasoning.Providers;

/// <summary>Settings of the Anthropic provider.</summary>
public sealed record AnthropicOptions
{
    /// <summary>The default model id (no date suffix); the model table is <see cref="AnthropicModels"/>.</summary>
    public const string DefaultModel = AnthropicModels.Default;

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
/// and the screenshot as an image block followed by the packed context. Calls go through the beta messages path; for the
/// models that support it (<see cref="AnthropicModels.SupportsServerFallback"/>) with server-side refusal fallback
/// (<c>server-side-fallback-2026-07-01</c>, <c>fallbacks: "default"</c>): a policy decline is answered by a fallback model
/// within the same call, and <see cref="LastUsage"/> names the model that actually answered. Haiku and unknown ids are sent
/// without it.
/// A refusal that survives the fallback becomes cannot_help (planning) or not_yet (verifying); a reply that fails
/// validation or hits the token limit gets one repair call. Rate limits are retried twice with back-off, server errors once.
/// Nothing is logged: not the key, not the image, not the reply.
/// </summary>
public sealed class AnthropicVisionModel : IVisionModel, IChatModel, IConnectionTest
{
    /// <summary>Provider name.</summary>
    public const string ProviderName = "Anthropic";

    /// <summary>The beta that enables <c>fallbacks</c> on the messages call.</summary>
    private const string FallbackBeta = "server-side-fallback-2026-07-01";

    private const int MaxRateLimitRetries = 2;
    private const int MaxServerRetries = 1;

    private readonly AnthropicOptions _options;
    private readonly AnthropicClient? _client;
    private readonly PromptBuilder _prompts = new();
    private UsageMeter _meter;

    /// <summary>Creates the provider. Without a key it reports <see cref="SetupProblem"/> and never calls the network.</summary>
    public AnthropicVisionModel(AnthropicOptions options)
    {
        _options = options;
        _meter = new UsageMeter(options.Model);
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
    public string? Endpoint => _options.Endpoint;

    /// <inheritdoc />
    public string? ModelLabel => AnthropicModels.ShortName(_options.Model);

    /// <inheritdoc />
    public ModelUsage? LastUsage => _meter.Snapshot();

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
        _meter = new UsageMeter(_options.Model);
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
        _meter = new UsageMeter(_options.Model);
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

    /// <summary>
    /// A text-only chat call (no image): the earlier turns as user and assistant messages, then the context block and the
    /// new message, with the chat schema. A refusal becomes the reply; a reply cut off at the token limit asks for a
    /// shorter one.
    /// </summary>
    public async Task<ChatReply> ChatAsync(ChatRequest request, CancellationToken cancellationToken)
    {
        _meter = new UsageMeter(_options.Model);
        var messages = new List<BetaMessageParam>(request.History.Count + 1);
        foreach (var turn in request.History)
        {
            messages.Add(turn.Role == ChatRole.Person
                ? new BetaUserMessageParam { Content = turn.Text }
                : new BetaAssistantMessageParam { Content = turn.Text });
        }

        messages.Add(new BetaUserMessageParam
        {
            Content = new List<BetaContentBlockParam>
            {
                new BetaTextBlockParam { Text = PromptBuilder.BuildChatContext(request) },
                new BetaTextBlockParam { Text = request.Message },
            },
        });
        var reply = await SendAsync(PromptBuilder.ChatSystemPrompt, ChatSchema.AsDictionary(), messages, cancellationToken);
        if (reply.Refusal is { } refused)
        {
            return new ChatReply { Text = refused };
        }

        if (reply.Truncated)
        {
            return new ChatReply { Text = "That answer got too long for my little bubble. Ask me for a shorter version?" };
        }

        var parsed = ResponseParser.ParseChat(reply.Text);
        return parsed.Ok
            ? parsed.Value!
            : throw new VisionModelException(VisionModelError.Malformed, $"The model's answer did not fit the chat format ({parsed.Error}).");
    }

    /// <inheritdoc />
    public async Task<string> TestConnectionAsync(CancellationToken cancellationToken)
    {
        var client = _client ?? throw new VisionModelException(VisionModelError.NotConfigured, SetupProblem!);
        try
        {
            var response = await client.Beta.Messages.Create(
                new MessageCreateParams
                {
                    Model = _options.Model,
                    MaxTokens = 16,
                    OutputConfig = new BetaOutputConfig { Effort = Effort.Low },
                    Messages = [new BetaUserMessageParam { Content = "Reply with the word OK." }],
                },
                cancellationToken).ConfigureAwait(false);
            return $"Connected: {response.Model.Raw()} answered.";
        }
        catch (AnthropicUnauthorizedException ex)
        {
            throw new VisionModelException(VisionModelError.NotConfigured, "Anthropic rejected the API key.", ex);
        }
        catch (AnthropicForbiddenException ex)
        {
            throw new VisionModelException(VisionModelError.NotConfigured, "This API key may not use the configured model.", ex);
        }
        catch (AnthropicRateLimitException ex)
        {
            throw new VisionModelException(VisionModelError.RateLimited, "Anthropic is rate limiting requests right now.", ex);
        }
        catch (Exception ex) when (IsTransient(ex))
        {
            throw new VisionModelException(VisionModelError.Unavailable, "I can't reach Anthropic right now.", ex);
        }
        catch (AnthropicApiException ex)
        {
            throw new VisionModelException(VisionModelError.Failed, $"The test call failed: {Shorten(ex.Message)}", ex);
        }
    }

    private Task<Reply> SendAsync(
        string system,
        Dictionary<string, JsonElement> schema,
        IReadOnlyList<ModelImage> images,
        IReadOnlyList<string> texts,
        CancellationToken cancellationToken)
    {
        var content = new List<BetaContentBlockParam>(images.Count + texts.Count);
        content.AddRange(images.Select(image => (BetaContentBlockParam)new BetaImageBlockParam
        {
            Source = new BetaBase64ImageSource { Data = Convert.ToBase64String(image.Bytes), MediaType = image.MediaType },
        }));
        content.AddRange(texts.Select(t => (BetaContentBlockParam)new BetaTextBlockParam { Text = t }));
        return SendAsync(system, schema, [new BetaUserMessageParam { Content = content }], cancellationToken);
    }

    private async Task<Reply> SendAsync(
        string system,
        Dictionary<string, JsonElement> schema,
        List<BetaMessageParam> messages,
        CancellationToken cancellationToken)
    {
        var client = _client ?? throw new VisionModelException(VisionModelError.NotConfigured, SetupProblem!);

        // The beta messages path. For the models that support server-side refusal fallback (AnthropicModels decides by id)
        // a policy decline is answered again by the fallback model the server picks for its category ("default"), inside
        // the same call. Other models (Haiku, custom ids) are sent without the beta and without fallbacks; a refusal there
        // is handled below like any surviving refusal. Structured output, low effort, the cached system prompt and no
        // thinking parameter are the same for all.
        var parameters = new MessageCreateParams
        {
            Model = _options.Model,
            MaxTokens = _options.MaxTokens,
            System = new List<BetaTextBlockParam> { new() { Text = system, CacheControl = new BetaCacheControlEphemeral() } },
            OutputConfig = new BetaOutputConfig { Effort = Effort.Low, Format = new BetaJsonOutputFormat { Schema = schema } },
            Messages = messages,
        };
        if (AnthropicModels.SupportsServerFallback(_options.Model))
        {
            parameters = parameters with { Betas = [FallbackBeta], Fallbacks = new Default() };
        }

        var rateLimited = 0;
        var serverErrors = 0;
        while (true)
        {
            try
            {
                // Counted before it is sent: a request that fails may still have carried the frame.
                _meter.Requests++;
                var response = await client.Beta.Messages.Create(parameters, cancellationToken).ConfigureAwait(false);
                _meter.Add(response);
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

    private static Reply Interpret(BetaMessage response)
    {
        var text = string.Concat(response.Content.Select(b => b.TryPickText(out BetaTextBlock? t) ? t.Text : string.Empty));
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

    /// <summary>Requests, tokens and the answering model of one public call (repairs and retries included).</summary>
    private sealed class UsageMeter(string requested)
    {
        private string? _served;
        private bool _fellBack;
        private long _input;
        private long _output;

        public int Requests { get; set; }

        /// <summary>Adds one response: its usage, and the model that answered (the fallback's when one took over).</summary>
        public void Add(BetaMessage response)
        {
            _input += response.Usage.InputTokens + (response.Usage.CacheReadInputTokens ?? 0) + (response.Usage.CacheCreationInputTokens ?? 0);
            _output += response.Usage.OutputTokens;
            _served = response.Model.Raw();
            foreach (var block in response.Content)
            {
                if (block.TryPickFallback(out BetaFallbackBlock? fallback))
                {
                    _fellBack = true;
                    _served = fallback.To.Model.Raw();
                }
            }
        }

        public ModelUsage Snapshot() => new(_served ?? requested, Requests, Requests > 0 ? _input : null, Requests > 0 ? _output : null, _fellBack);
    }

    /// <summary>What one kind of structured call needs: prompt, schema, parser, refusal mapping and a name for errors.</summary>
    private sealed record Call<T>(
        string System,
        Dictionary<string, JsonElement> Schema,
        Func<string?, ParseResult<T>> Parse,
        Func<string, T> Refused,
        string Format)
        where T : class;
}
