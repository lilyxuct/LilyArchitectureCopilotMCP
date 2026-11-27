using Architecture.Core.Services;
using ModelContextProtocol.Server;
using System;
using System.ComponentModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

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
    [Description(
        "Find architecture patterns using semantic search and reranking. " +
        "Results are candidates, not guaranteed relevant matches.")]
    public static async Task<string> SearchArchitectures(
        [Description("A question or description of the architecture problem.")]
    string query,
        SemanticPatternSearch search,
        OllamaPatternReranker reranker,
        PatternSearchOptions options,
        CancellationToken cancellationToken)
    {
        var candidates = await search.SearchAsync(query, cancellationToken);

        var relevantCandidates = candidates
            .Where(candidate =>
                candidate.Similarity >= options.MinimumSimilarity)
            .ToList();

        if (relevantCandidates.Count == 0)
        {
            return "No sufficiently relevant architecture patterns were found.";
        }

        var matches = await reranker.RerankAsync(
            query, relevantCandidates, cancellationToken);

        return "Reranked semantic candidates (check relevance before using):\n\n" +
            string.Join(
                "\n\n",
              matches.Select(pattern =>
    FormattableString.Invariant(
        $"{pattern.Name}: {pattern.Description} (embedding similarity: {pattern.Similarity:F3})")));
    }
}
