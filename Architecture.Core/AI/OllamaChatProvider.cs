using System.Net.Http;
using System.Net.Http.Json;
using System.Threading.Tasks;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;

namespace Architecture.Core.AI;

public class OllamaChatProvider : IToolCallingChatProvider
{
    private readonly HttpClient _httpClient;
    private readonly OllamaOptions _options;

    public OllamaChatProvider(
        HttpClient httpClient,
        OllamaOptions options)
    {
        _httpClient = httpClient;
        _options = options;
    }

    public async Task<string> AskAsync(string prompt)
    {
        var response =
            await _httpClient.PostAsJsonAsync(
                "/api/generate",
                new
                {
                    model = _options.Model,
                    prompt,
                    stream = false
                });

        response.EnsureSuccessStatusCode();

        var result =
            await response.Content.ReadFromJsonAsync<
                OllamaResponse>();

        return result?.Response ??
               "No response returned.";
    }

    public async Task<ChatMessage> ChatAsync(
    IReadOnlyList<ChatMessage> messages,
    IReadOnlyList<ChatToolDefinition> tools,
    CancellationToken cancellationToken = default)
    {
        var jsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
        };

        var request = new
        {
            model = _options.Model,
            stream = false,
            messages = messages.Select(message => new
            {
                role = message.Role switch
                {
                    ChatRole.System => "system",
                    ChatRole.User => "user",
                    ChatRole.Assistant => "assistant",
                    ChatRole.Tool => "tool",
                    _ => throw new ArgumentOutOfRangeException(
                        nameof(messages), "Unknown chat role.")
                },
                content = message.Content ?? string.Empty,
                tool_name = message.Role == ChatRole.Tool
                    ? message.ToolName
                        ?? throw new ArgumentException(
                            "Tool messages must have a tool name.", nameof(messages))
                    : null,
                tool_calls = message.ToolCalls?.Select(call => new
                {
                    function = new
                    {
                        name = call.Name,
                        arguments = call.Arguments
                    }
                }).ToArray()
            }).ToArray(),
            tools = tools.Select(tool => new
            {
                type = "function",
                function = new
                {
                    name = tool.Name,
                    description = tool.Description,
                    parameters = tool.InputSchema
                }
            }).ToArray()
        };

        using var response = await _httpClient.PostAsJsonAsync(
            "/api/chat", request, jsonOptions, cancellationToken);

        response.EnsureSuccessStatusCode();

        var result = await response.Content.ReadFromJsonAsync<OllamaChatResponse>(
            jsonOptions, cancellationToken);

        var message = result?.Message
            ?? throw new InvalidOperationException(
                "Ollama returned a response without a message.");

        if (message.Role != "assistant")
        {
            throw new InvalidOperationException(
                $"Expected an assistant message, but received '{message.Role}'.");
        }

        var calls = message.ToolCalls?.Select(call =>
        {
            var function = call.Function
                ?? throw new InvalidOperationException(
                    "Ollama returned a tool call without a function.");

            if (string.IsNullOrWhiteSpace(function.Name) ||
                function.Arguments.ValueKind != JsonValueKind.Object)
            {
                throw new InvalidOperationException(
                    "Ollama returned an invalid tool name or arguments.");
            }

            return new ChatToolCall(
                function.Name,
                function.Arguments.Clone());
        }).ToArray();

        if (string.IsNullOrWhiteSpace(message.Content) &&
            (calls is null || calls.Length == 0))
        {
            throw new InvalidOperationException(
                "Ollama returned neither text nor tool calls.");
        }

        return new ChatMessage(
            ChatRole.Assistant,
            message.Content,
            calls);
    }
}