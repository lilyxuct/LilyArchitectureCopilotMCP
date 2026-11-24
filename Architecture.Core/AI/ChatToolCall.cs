using System.Text.Json;

namespace Architecture.Core.AI;

public sealed record ChatToolCall(
    string Name,
    JsonElement Arguments,
    string? Id = null);