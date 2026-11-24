using System.Threading.Tasks;

namespace Architecture.Core.Services;

public interface IArchitectureAnalyzer
{
  string Analyze(
        string architecture);
}