using System.Net;
using System.Text;

namespace JOI.TestKit;

/// <summary>
/// Scripted HTTP handler for NimChatClient tests — no network involved.
/// Queue responses; each entry is the raw body (SSE text for streaming).
/// </summary>
public sealed class FakeNimHandler : HttpMessageHandler
{
    private readonly Queue<(HttpStatusCode Status, string Body)> _responses = new();

    public int CallCount { get; private set; }
    public List<string> RequestBodies { get; } = [];

    public void EnqueueSse(params string[] dataLines)
    {
        var sb = new StringBuilder();
        foreach (var line in dataLines)
        {
            sb.Append("data: ").Append(line).Append("\n\n");
        }
        sb.Append("data: [DONE]\n\n");
        _responses.Enqueue((HttpStatusCode.OK, sb.ToString()));
    }

    public void EnqueueJson(string json) =>
        _responses.Enqueue((HttpStatusCode.OK, json));

    public void EnqueueError(HttpStatusCode status, string jsonBody) =>
        _responses.Enqueue((status, jsonBody));

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        CallCount++;
        if (request.Content is not null)
        {
            RequestBodies.Add(await request.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
        }

        if (_responses.Count == 0)
        {
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("data: [DONE]\n\n", Encoding.UTF8, "text/event-stream")
            };
        }

        var (status, body) = _responses.Dequeue();
        var response = new HttpResponseMessage(status)
        {
            Content = new StringContent(body, Encoding.UTF8,
                status == HttpStatusCode.OK ? "text/event-stream" : "application/json")
        };
        return response;
    }
}
