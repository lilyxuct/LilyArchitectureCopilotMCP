using Architecture.Core.Models;
using Architecture.Core.Services;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Architecture.McpServer;

public class SqlitePatternKnowledgeService : IPatternKnowledgeService
{
    private readonly IDbContextFactory<ArchitectureDbContext> _contextFactory;

    public SqlitePatternKnowledgeService(
        IDbContextFactory<ArchitectureDbContext> contextFactory)
    {
        _contextFactory = contextFactory;
    }

    public PatternInfo? GetPattern(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var normalizedName = name.Trim().ToLowerInvariant();

        using var db = _contextFactory.CreateDbContext();

        var pattern = db.Patterns
            .AsNoTracking()
            .FirstOrDefault(p => p.Name.ToLower() == normalizedName);

        return pattern is null ? null : ToPatternInfo(pattern);
    }

    public IReadOnlyList<PatternInfo> Search(string query)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(query);

        var term = query.Trim().ToLowerInvariant();

        using var db = _contextFactory.CreateDbContext();

        var matches = db.Patterns
            .AsNoTracking()
            .Where(p =>
                p.Name.ToLower().Contains(term) ||
                p.Description.ToLower().Contains(term) ||
                p.Benefits.ToLower().Contains(term) ||
                p.Tradeoffs.ToLower().Contains(term))
            .OrderBy(p => p.Name)
            .Take(10)
            .ToList();

        return matches.Select(ToPatternInfo).ToList();
    }

    private static PatternInfo ToPatternInfo(ArchitecturePattern pattern)
    {
        return new PatternInfo
        {
            Name = pattern.Name,
            Description = pattern.Description,
            Benefits = pattern.Benefits
                .Split('\n', StringSplitOptions.RemoveEmptyEntries |
                             StringSplitOptions.TrimEntries)
                .ToList(),
            Tradeoffs = pattern.Tradeoffs
                .Split('\n', StringSplitOptions.RemoveEmptyEntries |
                              StringSplitOptions.TrimEntries)
                .ToList()
        };
    }
}