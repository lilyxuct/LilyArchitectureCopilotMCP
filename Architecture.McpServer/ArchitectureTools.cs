using Architecture.Core.Services;
using ModelContextProtocol.Server;
using System;
using System.ComponentModel;
using System.Linq;

namespace Architecture.McpServer;

[McpServerToolType]
public static class ArchitectureTools
{
    [McpServerTool(Name = "analyze_architecture")]
    [Description(
        "Analyze an architecture description for strengths, risks, " +
        "and recommendations. Currently supports monolith descriptions.")]
    public static string AnalyzeArchitecture(
        [Description("The system architecture to analyze.")]
        string architecture,
        IArchitectureAnalyzer analyzer)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(architecture);

        return analyzer.Analyze(architecture);
    }

    [McpServerTool(Name = "get_architecture_pattern")]
    [Description(
        "Get an architecture pattern's description, benefits, " +
        "and tradeoffs. Currently supports CQRS.")]
    public static string GetArchitecturePattern(
        [Description("The pattern name, such as CQRS.")]
        string name,
        IPatternKnowledgeService knowledgeService)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var pattern = knowledgeService.GetPattern(name);

        if (pattern is null)
        {
            return $"Pattern '{name}' was not found. Available patterns: CQRS.";
        }

        return $"{pattern.Name}\n{pattern.Description}\n\nBenefits:\n- " +
            string.Join("\n- ", pattern.Benefits) +
            "\n\nTradeoffs:\n- " +
            string.Join("\n- ", pattern.Tradeoffs);
    }

    [McpServerTool(Name = "search_architectures")]
    [Description("Search architecture patterns by name or descriptive text.")]
    public static string SearchArchitectures(
    [Description("Text to search for, such as deployment or CQRS.")]
    string query,
    IPatternKnowledgeService knowledgeService)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(query);

        var matches = knowledgeService.Search(query);

        if (matches.Count == 0)
        {
            return $"No architecture patterns matched '{query}'.";
        }

        return string.Join(
            "\n\n",
            matches.Select(pattern =>
                $"{pattern.Name}: {pattern.Description}"));
    }
}