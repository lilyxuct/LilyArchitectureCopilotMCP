using System.Threading.Tasks;

namespace Architecture.Core.AI;

public interface IChatProvider
{
    Task<string> AskAsync(string prompt);
}