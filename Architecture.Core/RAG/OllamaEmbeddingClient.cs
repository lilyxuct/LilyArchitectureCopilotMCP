using System;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace Architecture.Core.Rag;

public sealed class OllamaEmbeddingClient
{
    private readonly HttpClient _http;

    public string Model { get; }

    public OllamaEmbeddingClient(
        HttpClient http,
        string model = "nomic-embed-text")
    {
        _http = http;
        Model = model;
    }

    public async Task<float[]> EmbedAsync(
        string text,
        bool isQuery,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);

        // Nomic uses different prefixes for documents and search queries.
        var input = (isQuery ? "search_query: " : "search_document: ") + text;

        using var response = await _http.PostAsJsonAsync(
            "/api/embed",
            new
            {
                model = Model,
                input,
                truncate = false
            },
            cancellationToken);

        response.EnsureSuccessStatusCode();

        var result = await response.Content.ReadFromJsonAsync<EmbedResponse>(
            cancellationToken: cancellationToken);

        if (result?.Embeddings is not { Length: 1 } ||
            result.Embeddings[0] is not { Length: > 0 } vector ||
            vector.Any(value => !float.IsFinite(value)))
        {
            throw new InvalidOperationException(
                "Ollama returned invalid embeddings.");
        }

        var norm = Math.Sqrt(vector.Sum(value => (double)value * value));

        if (norm == 0)
        {
            throw new InvalidOperationException(
                "Ollama returned a zero-length embedding.");
        }

        return vector.Select(value => (float)(value / norm)).ToArray();
    }

    private sealed class EmbedResponse
    {
        [JsonPropertyName("embeddings")]
        public float[][]? Embeddings { get; set; }
    }
}