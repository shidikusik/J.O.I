using System.Text.Json.Serialization;

namespace JOI.AI;

/// <summary>OpenAI-compatible chat completion request (NVIDIA NIM).</summary>
public sealed class ChatCompletionRequest
{
    [JsonPropertyName("model")] public string Model { get; set; } = string.Empty;
    [JsonPropertyName("messages")] public List<RequestMessage> Messages { get; set; } = [];
    [JsonPropertyName("temperature")] public double Temperature { get; set; } = 0.8;
    [JsonPropertyName("top_p")] public double TopP { get; set; } = 0.95;
    [JsonPropertyName("max_tokens")] public int MaxTokens { get; set; } = 2048;
    [JsonPropertyName("stream")] public bool Stream { get; set; } = true;
    [JsonPropertyName("stop")] public List<string>? Stop { get; set; }
}

public sealed class RequestMessage
{
    [JsonPropertyName("role")] public string Role { get; set; } = "user";
    [JsonPropertyName("content")] public string Content { get; set; } = string.Empty;

    public static RequestMessage System(string content) => new() { Role = "system", Content = content };
    public static RequestMessage User(string content) => new() { Role = "user", Content = content };
    public static RequestMessage Assistant(string content) => new() { Role = "assistant", Content = content };
}

/// <summary>Non-streaming chat completion response.</summary>
public sealed class ChatCompletionResponse
{
    [JsonPropertyName("id")] public string? Id { get; set; }
    [JsonPropertyName("model")] public string? Model { get; set; }
    [JsonPropertyName("choices")] public List<Choice>? Choices { get; set; }
    [JsonPropertyName("usage")] public Usage? Usage { get; set; }
}

public sealed class Choice
{
    [JsonPropertyName("index")] public int Index { get; set; }
    [JsonPropertyName("message")] public ResponseMessage? Message { get; set; }
    [JsonPropertyName("delta")] public ResponseMessage? Delta { get; set; }
    [JsonPropertyName("finish_reason")] public string? FinishReason { get; set; }
}

public sealed class ResponseMessage
{
    [JsonPropertyName("role")] public string? Role { get; set; }
    [JsonPropertyName("content")] public string? Content { get; set; }
}

public sealed class Usage
{
    [JsonPropertyName("prompt_tokens")] public int PromptTokens { get; set; }
    [JsonPropertyName("completion_tokens")] public int CompletionTokens { get; set; }
    [JsonPropertyName("total_tokens")] public int TotalTokens { get; set; }
}

/// <summary>GET /models response.</summary>
public sealed class ModelListResponse
{
    [JsonPropertyName("data")] public List<ModelInfo>? Data { get; set; }
}

public sealed class ModelInfo
{
    [JsonPropertyName("id")] public string Id { get; set; } = string.Empty;
    [JsonPropertyName("owned_by")] public string? OwnedBy { get; set; }
    [JsonPropertyName("created")] public long? Created { get; set; }
}
