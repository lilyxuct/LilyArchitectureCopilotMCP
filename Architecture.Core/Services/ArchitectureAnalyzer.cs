using System;

namespace Architecture.Core.Services;

using System.Threading.Tasks;

public class ArchitectureAnalyzer : IArchitectureAnalyzer
{
    public string Analyze(string architecture)
    {
        if (architecture.Contains("monolith",
                StringComparison.OrdinalIgnoreCase))
        {
            return """
                Strengths
                - Simple deployment
                - Easier debugging

                Risks
                - Scaling challenges
                - Tight coupling

                Recommendation
                - Consider Modular Monolith first
                - Avoid premature microservices
                """;
        }

        return "No analysis available.";
    }
}