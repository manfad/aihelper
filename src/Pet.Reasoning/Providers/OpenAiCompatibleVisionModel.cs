using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Pet.Common.Reasoning;
using Pet.Common.Settings;
using Pet.Privacy;

namespace Pet.Reasoning.Providers;

/// <summary>Settings of the OpenAI-compatible provider.</summary>
public sealed record OpenAiCompatibleOptions
{
    /// <summary>The environment variable the key comes from when none is stored in settings.</summary>
    public const string ApiKeyVariable = "OPENAI_API_KEY";

    /// <summary>Base URL of the server (<c>http://localhost:1234</c>; a trailing <c>/v1</c> is accepted too).</summary>
    public string Endpoint { get; init; } = "http://localhost:1234";

    /// <summary>Model id on the server.</summary>
    public string Model { get; init; } = string.Empty;

    /// <summary>Bearer key; optional (local servers usually need none). Never logged.</summary>
    public string? ApiKey { get; init; }

    /// <summary>
    /// Whether the server accepts <c>response_format: {type: "json_schema", ...}</c>. Off: the schema is described in the
    /// system prompt instead, and the reply goes through the usual parser and repair call.
    /// </summary>
    public bool SupportsJsonSchema { get; init; } = true;

    /// <summary>Per-request timeout (local vision models can be slow).</summary>
    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(120);

    /// <summary>Output token cap per call.</summary>
    public int MaxTokens { get; init; } = 4096;

    /// <summary>Options from settings; the key is the stored DPAPI-protected one, else <see cref="ApiKeyVariable"/>.</summary>
    public static OpenAiCompatibleOptions FromSettings(PetSettings settings) => new()
    {
        Endpoint = settings.OpenAiEndpoint?.Trim() ?? string.Empty,
        Model = settings.OpenAiModel?.Trim() ?? string.Empty,
        ApiKey = SecretStore.Resolve(settings.OpenAiApiKeyProtected, ApiKeyVariable).Value,
        SupportsJsonSchema = settings.OpenAiSupportsJsonSchema,
    };
}

/// <summary>
/// <see cref="IVisionModel"/> over any OpenAI-compatible <c>POST {endpoint}/v1/chat/completions</c> server with image input
/// (plan section 6.1): OpenAI-style clouds, and LM Studio or Ollama on this computer, which is how a local model lands.
/// A thin <see cref="HttpClient"/> client: the screenshot as an <c>image_url</c> data URL, the packed context as text, the
/// step / verify / clarify schema as <c>response_format: json_schema</c> (strict) when the server supports it, otherwise
/// described in the system prompt. The reply goes through <see cref="ResponseParser"/> with one repair call. Frames stay
/// on the device when the endpoint is a loopback address (localhost, 127.0.0.1, ::1). Nothing is logged.
/// </summary>
public sealed class OpenAiCompatibleVisionModel : IVisionModel, IChatModel, IConnectionTest
{
    /// <summary>Provider name in settings.</summary>
    public const string ProviderName = "OpenAiCompatible";

    private const int MaxRateLimitRetries = 2;
    private const int MaxServerRetries = 1;

    // One connection pool for every instance (providers are rebuilt when settings change).
    private static readonly HttpMessageHandler SharedHandler = new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) };

    private readonly OpenAiCompatibleOptions _options;
    private readonly Uri? _completions;
    private readonly HttpClient _http;
    private readonly PromptBuilder _prompts = new();
    private ModelUsage? _usage;
    private int _requests;

    /// <summary>Creates the provider. Without a valid endpoint or model it reports <see cref="SetupProblem"/>.</summary>
    public OpenAiCompatibleVisionModel(OpenAiCompatibleOptions options)
    {
        _options = options;
        _completions = CompletionsUri(options.Endpoint);
        _http = new HttpClient(SharedHandler, disposeHandler: false) { Timeout = options.Timeout };
    }

    /// <summary>
    /// What the user sees: the model id when it runs on this computer ("Local (llava)"), otherwise the server's host
    /// ("Cloud (api.example.com)").
    /// </summary>
    public string Name => IsLocal ? (_options.Model.Length > 0 ? _options.Model : "local model") : _completions?.Host ?? "OpenAI-compatible";

    /// <inheritdoc />
    public bool SendsDataOffDevice => !IsLocal;

    /// <inheritdoc />
    public string? Endpoint => _completions is null ? _options.Endpoint : _completions.GetLeftPart(UriPartial.Authority) + _completions.AbsolutePath[..^"/chat/completions".Length];

    /// <inheritdoc />
    public ModelUsage? LastUsage => _usage;

    /// <inheritdoc />
    public string? SetupProblem =>
        _completions is null
            ? $"The OpenAI-compatible endpoint \"{_options.Endpoint}\" is not a valid http(s) URL. Fix it in Settings → Provider (for example http://localhost:1234 for LM Studio or http://localhost:11434 for Ollama)."
            : _options.Model.Length == 0
                ? "Set the model id for the OpenAI-compatible server in Settings → Provider (a vision model loaded on that server)."
                : null;

    /// <summary>True when the endpoint is a loopback address: frames stay on this computer.</summary>
    public bool IsLocal => _completions?.IsLoopback == true;

    /// <inheritdoc />
    public Task<StepResponse> PlanNextStepAsync(PlanRequest request, CancellationToken cancellationToken) =>
        AskAsync(PromptBuilder.PlanSystemPrompt, "step", StepSchema.Json, ResponseParser.ParseStep, StepResponse.Declined, [request.Image], _prompts.BuildPlanText(request), cancellationToken);

    /// <inheritdoc />
    public Task<VerifyResponse> VerifyAsync(VerifyRequest request, CancellationToken cancellationToken) =>
        AskAsync(
            PromptBuilder.VerifySystemPrompt,
            "verify",
            VerifySchema.Json,
            ResponseParser.ParseVerify,
            refusal => new VerifyResponse { Outcome = VerifyOutcome.NotYet, Explanation = refusal },
            [request.Image],
            _prompts.BuildVerifyText(request),
            cancellationToken);

    /// <inheritdoc />
    public Task<ClarifyResponse> ResolveAmbiguityAsync(ClarifyRequest request, CancellationToken cancellationToken) =>
        AskAsync(
            PromptBuilder.ClarifySystemPrompt,
            "clarify",
            ClarifySchema.Json,
            ResponseParser.ParseClarify,
            _ => new ClarifyResponse { Question = request.Instruction, Options = [.. request.Candidates.Select(c => c.Label)] },
            request.Crop is { } crop ? [request.Image, crop] : [request.Image],
            _prompts.BuildClarifyText(request),
            cancellationToken);

    /// <summary>
    /// A text-only chat call: the system prompt (with the schema in it when the server has no structured output), the
    /// earlier turns as user and assistant messages, then the context block and the new message.
    /// </summary>
    public async Task<ChatReply> ChatAsync(ChatRequest request, CancellationToken cancellationToken)
    {
        _requests = 0;
        _usage = new ModelUsage(_options.Model, 0);
        var uri = Ready();
        var system = _options.SupportsJsonSchema
            ? PromptBuilder.ChatSystemPrompt
            : PromptBuilder.ChatSystemPrompt + "\n\n" + Prompts.Fill(Prompts.SchemaInPrompt, new Dictionary<string, string> { ["schema"] = ChatSchema.Json });
        var messages = new JsonArray(new JsonObject { ["role"] = "system", ["content"] = system });
        foreach (var turn in request.History)
        {
            messages.Add(new JsonObject { ["role"] = turn.Role == ChatRole.Person ? "user" : "assistant", ["content"] = turn.Text });
        }

        messages.Add(new JsonObject
        {
            ["role"] = "user",
            ["content"] = PromptBuilder.BuildChatContext(request) + "\n\n" + request.Message,
        });
        var body = new JsonObject
        {
            ["model"] = _options.Model,
            ["max_tokens"] = _options.MaxTokens,
            ["messages"] = messages,
        };
        if (_options.SupportsJsonSchema)
        {
            body["response_format"] = new JsonObject
            {
                ["type"] = "json_schema",
                ["json_schema"] = new JsonObject { ["name"] = "chat", ["schema"] = JsonNode.Parse(ChatSchema.Json), ["strict"] = true },
            };
        }

        var reply = await PostAsync(uri, body, cancellationToken).ConfigureAwait(false);
        if (reply.Refusal is { } declined)
        {
            return new ChatReply { Text = declined };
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
        var uri = Ready();
        var body = new JsonObject
        {
            ["model"] = _options.Model,
            ["max_tokens"] = 8,
            ["messages"] = new JsonArray(new JsonObject { ["role"] = "user", ["content"] = "Reply with the word OK." }),
        };
        var reply = await PostAsync(uri, body, cancellationToken).ConfigureAwait(false);
        return $"Connected: {reply.Model ?? _options.Model} answered at {Endpoint}.";
    }

    private async Task<T> AskAsync<T>(
        string system,
        string format,
        string schemaJson,
        Func<string?, ParseResult<T>> parse,
        Func<string, T> refused,
        IReadOnlyList<ModelImage> images,
        string text,
        CancellationToken cancellationToken)
        where T : class
    {
        _requests = 0;
        _usage = new ModelUsage(_options.Model, 0);
        var uri = Ready();
        var first = await PostAsync(uri, Body(system, format, schemaJson, images, [text]), cancellationToken).ConfigureAwait(false);
        if (first.Refusal is { } declined)
        {
            return refused(declined);
        }

        var parsed = first.Truncated ? new ParseResult<T>(null, "the reply was cut off at the token limit; answer with a shorter JSON object") : parse(first.Text);
        if (parsed.Ok)
        {
            return parsed.Value!;
        }

        var repair = PromptBuilder.BuildRepairText(parsed.Error!, first.Text);
        var second = await PostAsync(uri, Body(system, format, schemaJson, images, [text, repair]), cancellationToken).ConfigureAwait(false);
        if (second.Refusal is { } declinedAgain)
        {
            return refused(declinedAgain);
        }

        var repaired = second.Truncated ? new ParseResult<T>(null, "the reply was cut off at the token limit") : parse(second.Text);
        return repaired.Ok
            ? repaired.Value!
            : throw new VisionModelException(VisionModelError.Malformed, $"The model's answer did not fit the {format} format ({repaired.Error}).");
    }

    private Uri Ready() =>
        SetupProblem is { } problem ? throw new VisionModelException(VisionModelError.NotConfigured, problem) : _completions!;

    private JsonObject Body(string system, string format, string schemaJson, IReadOnlyList<ModelImage> images, IReadOnlyList<string> texts)
    {
        var content = new JsonArray();
        foreach (var image in images)
        {
            content.Add(new JsonObject
            {
                ["type"] = "image_url",
                ["image_url"] = new JsonObject { ["url"] = $"data:{image.MediaType};base64,{Convert.ToBase64String(image.Bytes)}" },
            });
        }

        foreach (var text in texts)
        {
            content.Add(new JsonObject { ["type"] = "text", ["text"] = text });
        }

        var systemText = _options.SupportsJsonSchema
            ? system
            : system + "\n\n" + Prompts.Fill(Prompts.SchemaInPrompt, new Dictionary<string, string> { ["schema"] = schemaJson });
        var body = new JsonObject
        {
            ["model"] = _options.Model,
            ["max_tokens"] = _options.MaxTokens,
            ["temperature"] = 0,
            ["messages"] = new JsonArray(
                new JsonObject { ["role"] = "system", ["content"] = systemText },
                new JsonObject { ["role"] = "user", ["content"] = content }),
        };
        if (_options.SupportsJsonSchema)
        {
            body["response_format"] = new JsonObject
            {
                ["type"] = "json_schema",
                ["json_schema"] = new JsonObject { ["name"] = format, ["schema"] = JsonNode.Parse(schemaJson), ["strict"] = true },
            };
        }

        return body;
    }

    /// <summary>One request with the retry rules; maps failures to <see cref="VisionModelError"/>s.</summary>
    private async Task<Reply> PostAsync(Uri uri, JsonObject body, CancellationToken cancellationToken)
    {
        var json = body.ToJsonString();
        var rateLimited = 0;
        var serverErrors = 0;
        while (true)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, uri) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
            if (!string.IsNullOrWhiteSpace(_options.ApiKey))
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.ApiKey.Trim());
            }

            HttpResponseMessage response;
            try
            {
                // Counted before it is sent: a request that fails may still have carried the frame.
                _requests++;
                response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            }
            catch (HttpRequestException) when (serverErrors < MaxServerRetries)
            {
                serverErrors++;
                await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken).ConfigureAwait(false);
                continue;
            }
            catch (HttpRequestException ex)
            {
                throw new VisionModelException(VisionModelError.Unavailable, $"I can't reach {Where} right now. Is the server running?", ex);
            }
            catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
            {
                throw new VisionModelException(VisionModelError.Unavailable, "The model took too long to answer.", ex);
            }

            using (response)
            {
                var status = (int)response.StatusCode;
                if (response.IsSuccessStatusCode)
                {
                    var text = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                    var reply = Interpret(text);
                    _usage = new ModelUsage(reply.Model ?? _options.Model, _requests, reply.InputTokens, reply.OutputTokens);
                    return reply;
                }

                _usage = new ModelUsage(_options.Model, _requests);
                if (response.StatusCode == HttpStatusCode.TooManyRequests && rateLimited < MaxRateLimitRetries)
                {
                    rateLimited++;
                    await Task.Delay(TimeSpan.FromSeconds(2 * rateLimited * rateLimited), cancellationToken).ConfigureAwait(false);
                    continue;
                }

                if (status >= 500 && serverErrors < MaxServerRetries)
                {
                    serverErrors++;
                    await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken).ConfigureAwait(false);
                    continue;
                }

                var detail = Shorten(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
                throw status switch
                {
                    401 or 403 => new VisionModelException(VisionModelError.NotConfigured, $"{Where} rejected the request ({status}). Check the API key in Settings → Provider or {OpenAiCompatibleOptions.ApiKeyVariable}."),
                    429 => new VisionModelException(VisionModelError.RateLimited, $"{Where} is rate limiting requests right now. Try again in a minute."),
                    >= 500 => new VisionModelException(VisionModelError.Unavailable, $"{Where} had a server error ({status}). Try again in a moment."),
                    _ => new VisionModelException(
                        VisionModelError.Failed,
                        $"The model call failed ({status}): {detail}"
                            + (_options.SupportsJsonSchema ? " If the server does not support json_schema output, turn that option off in Settings → Provider." : string.Empty)),
                };
            }
        }
    }

    private string Where => IsLocal ? "The local model server" : _completions?.Host ?? "The server";

    /// <summary>Reads <c>choices[0].message</c>, the finish reason, the usage and the model that answered.</summary>
    private static Reply Interpret(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            var model = root.TryGetProperty("model", out var m) && m.ValueKind == JsonValueKind.String ? m.GetString() : null;
            long? input = null;
            long? output = null;
            if (root.TryGetProperty("usage", out var usage) && usage.ValueKind == JsonValueKind.Object)
            {
                input = usage.TryGetProperty("prompt_tokens", out var p) && p.TryGetInt64(out var pv) ? pv : null;
                output = usage.TryGetProperty("completion_tokens", out var c) && c.TryGetInt64(out var cv) ? cv : null;
            }

            if (!root.TryGetProperty("choices", out var choices) || choices.ValueKind != JsonValueKind.Array || choices.GetArrayLength() == 0)
            {
                return new Reply(string.Empty, false, null, model, input, output);
            }

            var choice = choices[0];
            var finish = choice.TryGetProperty("finish_reason", out var f) && f.ValueKind == JsonValueKind.String ? f.GetString() : null;
            var message = choice.TryGetProperty("message", out var msg) ? msg : default;
            var content = message.ValueKind == JsonValueKind.Object && message.TryGetProperty("content", out var t) && t.ValueKind == JsonValueKind.String
                ? t.GetString() ?? string.Empty
                : string.Empty;
            var refusal = message.ValueKind == JsonValueKind.Object && message.TryGetProperty("refusal", out var r) && r.ValueKind == JsonValueKind.String
                ? r.GetString()
                : null;
            if (!string.IsNullOrWhiteSpace(refusal) || finish == "content_filter")
            {
                return new Reply(content, false, string.IsNullOrWhiteSpace(refusal) ? "I can't help with that one." : $"I can't help with that one: {refusal}", model, input, output);
            }

            return new Reply(content, finish == "length", null, model, input, output);
        }
        catch (JsonException ex)
        {
            throw new VisionModelException(VisionModelError.Failed, "The server's answer was not valid JSON. Is the endpoint an OpenAI-compatible API?", ex);
        }
    }

    /// <summary><c>{endpoint}/v1/chat/completions</c>, or null when the endpoint is not an absolute http(s) URL.</summary>
    private static Uri? CompletionsUri(string endpoint)
    {
        if (!Uri.TryCreate(endpoint?.Trim(), UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
        {
            return null;
        }

        var path = uri.AbsolutePath.TrimEnd('/');
        if (!path.EndsWith("/v1", StringComparison.OrdinalIgnoreCase))
        {
            path += "/v1";
        }

        return new UriBuilder(uri) { Path = path + "/chat/completions", Query = string.Empty, Fragment = string.Empty }.Uri;
    }

    private static string Shorten(string message) => message.Length <= 200 ? message : message[..199] + "…";

    private sealed record Reply(string Text, bool Truncated, string? Refusal, string? Model, long? InputTokens, long? OutputTokens);
}
