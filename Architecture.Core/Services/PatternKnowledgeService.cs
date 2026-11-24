using Architecture.Core.Models;
using System.Collections.Generic;
using System;
using System.Linq;

namespace Architecture.Core.Services;

public class PatternKnowledgeService : IPatternKnowledgeService
{
    private readonly Dictionary<string, PatternInfo> _patterns =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["cqrs"] = new PatternInfo
            {
                Name = "CQRS",
                Description =
                    "Separates commands from queries.",
                Benefits =
                [
                    "Scales read and write workloads independently",
                    "Optimized read models",
                    "Supports Event Sourcing"
                ],
                Tradeoffs =
                [
                    "Higher complexity",
                    "Eventual consistency",
                    "Additional infrastructure"
                ]
            }
        };

    public PatternInfo? GetPattern(string name)
    {
        return _patterns.GetValueOrDefault(name);
    }

    public IReadOnlyList<PatternInfo> Search(string query)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(query);

        var term = query.Trim();

        return _patterns.Values
            .Where(pattern =>
                pattern.Name.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                pattern.Description.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                pattern.Benefits.Any(benefit =>
                    benefit.Contains(term, StringComparison.OrdinalIgnoreCase)) ||
                pattern.Tradeoffs.Any(tradeoff =>
                    tradeoff.Contains(term, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(pattern => pattern.Name)
            .Take(10)
            .ToList();
    }
}