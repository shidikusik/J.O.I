using JOI.Core.Models;

namespace JOI.Core.Contracts;

/// <summary>Streams assistant replies for the current session.</summary>
public interface IChatEngine
{
    /// <summary>
    /// Sends the conversation context to the model and yields incremental text deltas.
    /// The engine persists messages itself; callers just consume the stream.
    /// </summary>
    IAsyncEnumerable<string> StreamReplyAsync(
        string conversationId,
        string userMessage,
        IProgress<string>? deltaProgress = null,
        CancellationToken ct = default);

    /// <summary>Cancels the in-flight generation, if any.</summary>
    void Stop();
}
