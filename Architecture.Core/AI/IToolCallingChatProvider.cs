using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Architecture.Core.AI;

public interface IToolCallingChatProvider : IChatProvider
{
    Task<ChatMessage> ChatAsync(
        IReadOnlyList<ChatMessage> messages,
        IReadOnlyList<ChatToolDefinition> tools,
        CancellationToken cancellationToken = default);
}