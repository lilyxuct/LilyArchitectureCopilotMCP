using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Architecture.Core.AI;

public sealed class OllamaChatResponse
{
    [JsonPropertyName("message")]
    public OllamaMessage? Message { get; set; }
}

public sealed class OllamaMessage
{
    [JsonPropertyName("role")]
    public string? Role { get; set; }

    [JsonPropertyName("content")]
    public string? Content { get; set; }

    [JsonPropertyName("tool_calls")]
    public List<OllamaToolCall>? ToolCalls { get; set; }
}

public sealed class OllamaToolCall
{
    [JsonPropertyName("function")]
    public OllamaFunctionCall? Function { get; set; }
}

public sealed class OllamaFunctionCall
{
    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("arguments")]
    public JsonElement Arguments { get; set; }
}