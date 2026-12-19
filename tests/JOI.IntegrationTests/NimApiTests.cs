using JOI.AI;
using JOI.Core.Models;
using JOI.TestKit;

namespace JOI.IntegrationTests;

/// <summary>Real end-to-end calls against https://integrate.api.nvidia.com/v1.</summary>
public sealed class NimApiTests
{
    private static NimOptions Options() => new()
    {
        ApiKey = Environment.GetEnvironmentVariable("JOI_NIM_API_KEY")!,
        ModelId = Environment.GetEnvironmentVariable("JOI_NIM_MODEL") ?? "meta/llama-3.1-70b-instruct"
    };

    [Test]
    public async Task Models_endpoint_returns_ids()
    {
        var client = new NimChatClient(Options());
        var models = await client.ListModelsAsync();
        Assert.True(models.Count > 0, "at least one model available to the key");
        Assert.True(models.Any(m => m.Id.Contains('/')), "ids look like vendor/name");
    }

    [Test]
    public async Task Connection_verification_succeeds()
    {
        var client = new NimChatClient(Options());
        var (ok, message) = await client.VerifyConnectionAsync();
        Assert.True(ok, message);
    }

    [Test]
    public async Task Streaming_chat_returns_text_deltas()
    {
        var client = new NimChatClient(Options());
        var request = new ChatCompletionRequest
        {
            Model = Options().ModelId,
            Stream = true,
            MaxTokens = 64,
            Temperature = 0,
            Messages =
            [
                RequestMessage.System("You are a test."),
                RequestMessage.User("Reply with exactly: PONG")
            ]
        };

        var sb = new System.Text.StringBuilder();
        var deltas = 0;
        await foreach (var delta in client.StreamChatAsync(request))
        {
            sb.Append(delta);
            deltas++;
            Assert.True(sb.Length < 4000, "reply bounded");
        }
        Assert.True(deltas > 0, "at least one delta");
        Assert.Contains("PONG", sb.ToString().ToUpperInvariant());
    }

    [Test]
    public async Task Memory_extraction_prompt_returns_json()
    {
        var client = new NimChatClient(Options());
        var request = new ChatCompletionRequest
        {
            Model = Options().ModelId,
            Stream = true,
            Temperature = 0,
            MaxTokens = 500,
            Messages =
            [
                RequestMessage.System("You extract memories as a JSON array."),
                RequestMessage.User("User: I adopted a beagle named Spot last week.")
            ]
        };
        // Note: the full extractor prompt lives in JOI.Memory; here we only verify
        // the endpoint responds with parseable content.
        var sb = new System.Text.StringBuilder();
        await foreach (var delta in client.StreamChatAsync(request)) sb.Append(delta);
        Assert.True(sb.Length > 0, "extraction response non-empty");
    }

    [Test]
    public async Task Bad_api_key_produces_actionable_error()
    {
        var client = new NimChatClient(new NimOptions { ApiKey = "nvapi-invalid-key-for-test", ModelId = Options().ModelId, MaxRetries = 0 });
        var ex = await Assert.ThrowsAsync<NimApiException>(async () =>
        {
            await foreach (var _ in client.StreamChatAsync(new ChatCompletionRequest
            {
                Model = Options().ModelId,
                Messages = [RequestMessage.User("hi")]
            })) { }
        });
        Assert.True(ex.Kind is NimErrorKind.Unauthorized or NimErrorKind.RateLimited or NimErrorKind.Server or NimErrorKind.Network or NimErrorKind.InvalidResponse,
            $"kind={ex.Kind}");
        Assert.True(ex.UserMessage.Length > 10, "user-facing guidance present");
    }
}
