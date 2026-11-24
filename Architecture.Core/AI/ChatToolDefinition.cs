using System.Text.Json;

namespace Architecture.Core.AI;

public sealed record ChatToolDefinition(
    string Name,
    string? Description,
    JsonElement InputSchema);