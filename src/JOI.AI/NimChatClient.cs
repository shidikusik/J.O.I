using System.Net;
using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using JOI.AI.Internal;

namespace JOI.AI;

/// <summary>
/// NVIDIA NIM OpenAI-compatible client: streaming chat completions over SSE,
/// transient-failure retries (only before the first token is delivered),
/// idle timeouts and model listing.
/// </summary>
public sealed class NimChatClient : IAsyncDisposable
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = null,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
    };

    private readonly HttpClient _http;
    private readonly bool _ownsHttp;
    private readonly NimOptions _options;

    public NimChatClient(NimOptions options, HttpMessageHandler? handler = null)
    {
        _options = options;
        _http = handler is null ? new HttpClient() : new HttpClient(handler, disposeHandler: true);
        _ownsHttp = true;
        _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
    }

    /// <summary>Test hook: reuse an existing HttpClient.</summary>
    public NimChatClient(NimOptions options, HttpClient http)
    {
        _options = options;
        _http = http;
        _ownsHttp = false;
        if (_http.DefaultRequestHeaders.Accept.Count == 0)
        {
            _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        }
    }

    public NimOptions Options => _options;

    /// <summary>
    /// Streams assistant text deltas. Each item is a non-empty text fragment.
    /// Throws <see cref="NimApiException"/> on failures.
    /// </summary>
    public async IAsyncEnumerable<string> StreamChatAsync(
        ChatCompletionRequest request,
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        if (!_options.HasApiKey)
        {
            throw new NimApiException(NimErrorKind.NotConfigured, "API key is missing.");
        }

        request.Stream = true;
        var payload = JsonSerializer.Serialize(request, JsonOpts);
        var attempts = 0;

        while (true)
        {
            ct.ThrowIfCancellationRequested();

            // Phase 1 — open the response. Full try/catch freedom (no yields here).
            var (response, openError) = await OpenStreamAsync(payload, ct).ConfigureAwait(false);
            if (response is null)
            {
                attempts++;
                var error = openError!;
                if (!error.IsTransient || attempts > _options.MaxRetries)
                {
                    throw error;
                }
                await Task.Delay(Backoff.Delay(attempts - 1), ct).ConfigureAwait(false);
                continue;
            }

            // Phase 2 — deliver deltas. Only try/finally around yields (legal in iterators).
            try
            {
                await foreach (var delta in ReadStreamAsync(response, ct).ConfigureAwait(false))
                {
                    yield return delta;
                }
            }
            finally
            {
                response.Dispose();
            }
            yield break;
        }
    }

    /// <summary>Non-streaming completion — used for internal utility calls (titles, extraction).</summary>
    public async Task<string> CompleteAsync(ChatCompletionRequest request, CancellationToken ct = default)
    {
        request.Stream = false;
        var sb = new StringBuilder();
        await foreach (var delta in StreamChatAsync(request, ct).ConfigureAwait(false))
        {
            sb.Append(delta);
        }
        return sb.ToString();
    }

    /// <summary>GET /models — available model ids (empty list if the endpoint is unsupported).</summary>
    public async Task<IReadOnlyList<ModelInfo>> ListModelsAsync(CancellationToken ct = default)
    {
        if (!_options.HasApiKey)
        {
            throw new NimApiException(NimErrorKind.NotConfigured, "API key is missing.");
        }

        var attempts = 0;
        while (true)
        {
            attempts++;
            try
            {
                using var message = new HttpRequestMessage(HttpMethod.Get, BuildUri("/models"));
                message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.ApiKey);
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                cts.CancelAfter(_options.Timeout);
                using var response = await _http.SendAsync(message, cts.Token).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode)
                {
                    var body = await SafeReadBody(response, cts.Token).ConfigureAwait(false);
                    if ((int)response.StatusCode is 404 or 405)
                    {
                        return Array.Empty<ModelInfo>();
                    }
                    throw Classify(response.StatusCode, body);
                }
                await using var stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
                var list = await JsonSerializer.DeserializeAsync<ModelListResponse>(stream, JsonOpts, ct).ConfigureAwait(false);
                return list?.Data ?? [];
            }
            catch (NimApiException ex) when (ex.IsTransient && attempts <= _options.MaxRetries)
            {
                await Task.Delay(Backoff.Delay(attempts - 1), ct).ConfigureAwait(false);
            }
        }
    }

    /// <summary>Verifies connectivity + key by calling GET /models.</summary>
    public async Task<(bool Ok, string Message)> VerifyConnectionAsync(CancellationToken ct = default)
    {
        try
        {
            var models = await ListModelsAsync(ct).ConfigureAwait(false);
            return (true, models.Count > 0
                ? $"Connected. {models.Count} model(s) available."
                : "Connected. This endpoint does not expose a model list — enter a Model ID manually.");
        }
        catch (NimApiException ex)
        {
            return (false, ex.UserMessage);
        }
    }

    private Uri BuildUri(string path) => new(_options.BaseUrl.TrimEnd('/') + path);

    /// <summary>Opens the SSE response; never throws — returns the classified error instead.</summary>
    private async Task<(HttpResponseMessage? Response, NimApiException? Error)> OpenStreamAsync(string payload, CancellationToken ct)
    {
        HttpResponseMessage? response = null;
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(_options.Timeout);
            using var message = new HttpRequestMessage(HttpMethod.Post, BuildUri("/chat/completions"))
            {
                Content = new StringContent(payload, Encoding.UTF8, "application/json")
            };
            message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.ApiKey);

            response = await _http.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, cts.Token)
                .ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                var body = await SafeReadBody(response, cts.Token).ConfigureAwait(false);
                var status = response.StatusCode;
                response.Dispose();
                return (null, Classify(status, body));
            }
            return (response, null);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            response?.Dispose();
            return (null, new NimApiException(NimErrorKind.Cancelled, "Cancelled by user."));
        }
        catch (OperationCanceledException ex)
        {
            response?.Dispose();
            return (null, new NimApiException(NimErrorKind.Timeout, "Request timed out.", inner: ex));
        }
        catch (HttpRequestException ex)
        {
            response?.Dispose();
            return (null, new NimApiException(NimErrorKind.Network, "Network error: " + ex.Message, inner: ex));
        }
        catch (IOException ex)
        {
            response?.Dispose();
            return (null, new NimApiException(NimErrorKind.Network, "Stream error: " + ex.Message, inner: ex));
        }
        catch (NimApiException ex)
        {
            response?.Dispose();
            return (null, ex);
        }
    }

    /// <summary>
    /// Reads SSE deltas. Exceptions are converted to <see cref="NimApiException"/>
    /// inside try/catch blocks that do not contain yields (legal iterator pattern).
    /// </summary>
    private async IAsyncEnumerable<string> ReadStreamAsync(HttpResponseMessage response, [EnumeratorCancellation] CancellationToken ct)
    {
        await using var stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        var sse = new SseReader();
        using var idleCts = CancellationTokenSource.CreateLinkedTokenSource(ct);

        while (true)
        {
            string? chunk;
            try
            {
                // Idle timeout: reset before every read so long generations are allowed.
                idleCts.CancelAfter(_options.Timeout);
                var buffer = new char[1024];
                var read = await reader.ReadAsync(buffer.AsMemory(), idleCts.Token).ConfigureAwait(false);
                chunk = read <= 0 ? null : new string(buffer, 0, read);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw new NimApiException(NimErrorKind.Cancelled, "Cancelled by user.");
            }
            catch (OperationCanceledException ex)
            {
                throw new NimApiException(NimErrorKind.Timeout, "Stream idle timeout.", inner: ex);
            }
            catch (IOException ex)
            {
                throw new NimApiException(NimErrorKind.Network, "Stream error: " + ex.Message, inner: ex);
            }

            if (chunk is null) break;

            foreach (var payload in sse.Feed(chunk))
            {
                if (ct.IsCancellationRequested) yield break; // Stop() ends the stream gracefully
                if (payload == "[DONE]") yield break;

                var delta = ParseDelta(payload); // may throw NimApiException — outside any try
                if (!string.IsNullOrEmpty(delta))
                {
                    yield return delta;
                }
            }
        }

        var tail = sse.Flush();
        if (!string.IsNullOrEmpty(tail))
        {
            var delta = ParseDelta(tail);
            if (!string.IsNullOrEmpty(delta)) yield return delta;
        }
    }

    private static string? ParseDelta(string payload)
    {
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(payload);
        }
        catch (JsonException)
        {
            return null;
        }

        using (doc)
        {
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return null;

            if (doc.RootElement.TryGetProperty("error", out var err))
            {
                var msg = err.ValueKind == JsonValueKind.Object && err.TryGetProperty("message", out var em)
                    ? em.GetString()
                    : err.ToString();
                throw new NimApiException(NimErrorKind.Server, "Stream error: " + msg);
            }

            if (!doc.RootElement.TryGetProperty("choices", out var choices) ||
                choices.ValueKind != JsonValueKind.Array || choices.GetArrayLength() == 0)
            {
                return null;
            }

            var choice = choices[0];
            if (!choice.TryGetProperty("delta", out var delta)) return null;
            if (delta.ValueKind == JsonValueKind.Object &&
                delta.TryGetProperty("content", out var content) &&
                content.ValueKind == JsonValueKind.String)
            {
                return content.GetString();
            }
            return null;
        }
    }

    private static async Task<string> SafeReadBody(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false));
            var chars = new char[2048];
            var n = await reader.ReadAsync(chars.AsMemory(), ct).ConfigureAwait(false);
            return new string(chars, 0, n);
        }
        catch
        {
            return string.Empty;
        }
    }

    private static NimApiException Classify(HttpStatusCode status, string body)
    {
        var code = (int)status;
        var snippet = body.Length > 300 ? body[..300] : body;
        return code switch
        {
            401 or 403 => new NimApiException(NimErrorKind.Unauthorized, $"Auth failed ({code}): {snippet}", code),
            429 => new NimApiException(NimErrorKind.RateLimited, $"Rate limited (429): {snippet}", code),
            408 => new NimApiException(NimErrorKind.Timeout, $"Request timeout (408): {snippet}", code),
            >= 500 => new NimApiException(NimErrorKind.Server, $"Server error ({code}): {snippet}", code),
            >= 400 => new NimApiException(NimErrorKind.InvalidResponse, $"Request rejected ({code}): {snippet}", code),
            _ => new NimApiException(NimErrorKind.Network, $"Unexpected status ({code})", code)
        };
    }

    public ValueTask DisposeAsync()
    {
        if (_ownsHttp) _http.Dispose();
        return ValueTask.CompletedTask;
    }
}
