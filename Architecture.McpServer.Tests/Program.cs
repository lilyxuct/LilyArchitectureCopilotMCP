using Architecture.Core.Rag;
using Architecture.McpServer;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.VisualBasic.FileIO;
using System.Net;
using System.Text;
using System.Text.Json;

// Run with dotnet run --project Architecture.McpServer.Tests; append -- --live for Ollama.
var path = Path.Combine(Path.GetTempPath(), $"pattern-search-{Guid.NewGuid():N}.db");
var options = new DbContextOptionsBuilder<ArchitectureDbContext>()
    .UseSqlite($"Data Source={path};Pooling=False").Options;
var factory = new TestContextFactory(options);
try
{
    int patternCount;
    await using (var db = factory.CreateDbContext())
    {
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync("20261124145548_SeedAdditionalPatterns");
        patternCount = await db.Patterns.CountAsync();
        Check(patternCount == 15, "Old migration seeds 15 patterns");
        await db.Database.MigrateAsync();
        Check(await db.Patterns.CountAsync() == patternCount, "Migration preserves patterns");
        Check(await db.Patterns.AllAsync(p => p.EmbeddingJson == null),
            "Existing patterns start without embeddings");
    }

    using var handler = new EmbeddingHandler();
    using var http = new HttpClient(handler) { BaseAddress = new Uri("http://localhost") };
    var embeddings = new OllamaEmbeddingClient(http);
    using (var search = new SemanticPatternSearch(factory, embeddings))
    {
        await ExpectFailure<ArgumentException>(() => search.SearchAsync(" "));
        Check(handler.Calls == 0, "Blank queries do not call Ollama");
        var callsBeforeSearch = handler.Calls;
        var hits = await search.SearchAsync("publish events reliably after commit");
        Check(hits.Count == Math.Min(10, patternCount) && hits[0].Name == "Transactional Outbox",
            "Semantic search ranks top three without substring matching");
        Check(handler.Calls - callsBeforeSearch == patternCount + 1,
            "Initial search embeds each pattern and one query");
    }

    using (var search = new SemanticPatternSearch(factory, embeddings))
    {
        var callsBeforeSearch = handler.Calls;
        await search.SearchAsync("publish events reliably after commit");
        Check(handler.Calls - callsBeforeSearch == 1,
            "Vectors survive service recreation; only the query is embedded");
        await using (var db = factory.CreateDbContext())
        {
            var pattern = await db.Patterns.SingleAsync(p => p.Id == 4);
            pattern.Description += " Updated.";
            await db.SaveChangesAsync();
        }
        callsBeforeSearch = handler.Calls;
        await search.SearchAsync("publish events reliably after commit");
        Check(handler.Calls - callsBeforeSearch == 2,
            "Only one changed pattern and one query are re-embedded");
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        await ExpectFailure<OperationCanceledException>(() => search.SearchAsync("test", cancelled.Token));
        handler.Fail = true;
        await ExpectFailure<HttpRequestException>(() => search.SearchAsync("test"));
        handler.Fail = false;
        var reranker = new OllamaPatternReranker(http);
        var searchOptions = new PatternSearchOptions(0.60);

        var text = await ArchitectureTools.SearchArchitectures(
            "test",
            search,
            reranker,
            searchOptions,
            CancellationToken.None);
        Check(text.Contains("Transactional Outbox") && text.Contains("similarity:"),
            "MCP tool returns named candidates with scores");
    }

    using (var search = new SemanticPatternSearch(factory, new OllamaEmbeddingClient(http, "new-model")))
    {
        var before = handler.Calls;
        await search.SearchAsync("test");
        Check(handler.Calls - before == patternCount + 1,
            "Model changes re-embed each pattern and one query");
    }

    await using (var db = factory.CreateDbContext())
    {
        var pattern = await db.Patterns.FirstAsync();
        pattern.EmbeddingJson = "[0,0]";
        await db.SaveChangesAsync();
    }
    using (var search = new SemanticPatternSearch(factory, new OllamaEmbeddingClient(http, "new-model")))
    {
        await ExpectFailure<InvalidDataException>(() => search.SearchAsync("test"));
    }

    if (args.Contains("--live"))
    {
        using var liveHttp = new HttpClient
        {
            BaseAddress = new Uri("http://localhost:11434"),
            Timeout = TimeSpan.FromMinutes(5)
        };
        using var liveSearch = new SemanticPatternSearch(factory, new OllamaEmbeddingClient(liveHttp));
        var hits = await liveSearch.SearchAsync("How can I keep publishing events reliable after saving a database change?");
        Console.WriteLine("Live results: " + string.Join(", ", hits.Select(h => $"{h.Name} ({h.Similarity:F3})")));
        Check(hits.Any(h => h.Name == "Transactional Outbox"), "Live Ollama ranks Outbox in top three");
        await using var db = factory.CreateDbContext();
        Check(await db.Patterns.AllAsync(p => p.EmbeddingJson != null && p.EmbeddingModel == "nomic-embed-text"),
            "Live embeddings are persisted");
    }

    await using (var db = factory.CreateDbContext())
    {
        await db.Patterns.ExecuteDeleteAsync();
    }
    using (var search = new SemanticPatternSearch(factory, embeddings))
    {
        var before = handler.Calls;
        Check((await search.SearchAsync("test")).Count == 0 && handler.Calls == before,
            "Empty database returns no candidates without embedding");
    }
    Console.WriteLine("All semantic search checks passed.");
}
finally
{
    SqliteConnection.ClearAllPools();
    File.Delete(path);
}

static void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
    Console.WriteLine("PASS: " + message);
}

static async Task ExpectFailure<T>(Func<Task> operation) where T : Exception
{
    try { await operation(); }
    catch (T) { Console.WriteLine("PASS: Expected " + typeof(T).Name); return; }
    throw new InvalidOperationException("Expected " + typeof(T).Name);
}

sealed class TestContextFactory(DbContextOptions<ArchitectureDbContext> options)
    : IDbContextFactory<ArchitectureDbContext>
{
    public ArchitectureDbContext CreateDbContext() => new(options);
}

sealed class EmbeddingHandler : HttpMessageHandler
{
    public int Calls { get; private set; }
    public bool Fail { get; set; }

    protected override async Task<HttpResponseMessage> SendAsync(
     HttpRequestMessage request,
     CancellationToken cancellationToken)
    {
        if (Fail)
        {
            Calls++;
            return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
        }

        using var body = JsonDocument.Parse(
            await request.Content!.ReadAsStringAsync(cancellationToken));

        if (request.RequestUri?.AbsolutePath == "/api/chat")
        {
            var userMessage = body.RootElement
                .GetProperty("messages")[1]
                .GetProperty("content")
                .GetString()
                ?? throw new InvalidDataException("Missing reranker input.");

            using var input = JsonDocument.Parse(userMessage);

            var ids = input.RootElement
                .GetProperty("candidates")
                .EnumerateArray()
                .Select(candidate => candidate.GetProperty("Id").GetInt32())
                .ToArray();

            var content = JsonSerializer.Serialize(new { rankedIds = ids });
            var response = JsonSerializer.Serialize(new
            {
                message = new { content }
            });

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    response, Encoding.UTF8, "application/json")
            };
        }

        Calls++;

        var embeddingInput = body.RootElement.GetProperty("input").GetString()!;
        var relevant =
            embeddingInput.StartsWith("search_query: ", StringComparison.Ordinal) ||
            embeddingInput.Contains("Transactional Outbox", StringComparison.Ordinal);

        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(
                relevant
                    ? "{\"embeddings\":[[1,0]]}"
                    : "{\"embeddings\":[[0,1]]}",
                Encoding.UTF8,
                "application/json")
        };
    }
}
