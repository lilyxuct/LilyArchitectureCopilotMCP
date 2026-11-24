using System.Text.Json.Serialization;

namespace Architecture.Core.AI;

public class OllamaResponse
{
    [JsonPropertyName("response")]
    public string Response { get; set; } = string.Empty;
}