using Architecture.Core.Services;
using Architecture.Core.Rag;
using Architecture.McpServer;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Server;
using System;
using System.IO;
using System.Net.Http;
using System.Globalization;



var builder = Host.CreateApplicationBuilder(
    new HostApplicationBuilderSettings
    {
        Args = args,
        ContentRootPath = AppContext.BaseDirectory
    });

// Keep stdout reserved for MCP messages.
builder.Logging.ClearProviders();
builder.Logging.AddConsole(options =>
{
    options.LogToStandardErrorThreshold = LogLevel.Trace;
});

// Store the SQLite database outside the build output directory.
var dataDirectory = Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
    "ArchitectureCopilot");

Directory.CreateDirectory(dataDirectory);

var connectionString = new SqliteConnectionStringBuilder
{
    DataSource = Path.Combine(dataDirectory, "architecture.db")
}.ToString();

builder.Services.AddDbContextFactory<ArchitectureDbContext>(
    options => options.UseSqlite(connectionString));

builder.Services.AddSingleton<
    IPatternKnowledgeService, SqlitePatternKnowledgeService>();

builder.Services.AddSingleton(_ => new HttpClient
{
    BaseAddress = new Uri("http://localhost:11434"),
    Timeout = TimeSpan.FromMinutes(5)
});
builder.Services.AddSingleton(services => new OllamaEmbeddingClient(
    services.GetRequiredService<HttpClient>()));
builder.Services.AddSingleton<SemanticPatternSearch>();

var thresholdText = builder.Configuration["PatternSearch:MinimumSimilarity"];

if (!double.TryParse(
        thresholdText,
        NumberStyles.Float,
        CultureInfo.InvariantCulture,
        out var minimumSimilarity) ||
    !double.IsFinite(minimumSimilarity) ||
    minimumSimilarity < -1 ||
    minimumSimilarity > 1)
{
    throw new InvalidOperationException(
        "Configure PatternSearch:MinimumSimilarity as a number from -1 to 1.");
}

builder.Services.AddSingleton(
    new PatternSearchOptions(minimumSimilarity));

builder.Services.AddSingleton<OllamaPatternReranker>();

builder.Services.AddSingleton<
    IArchitectureAnalyzer, ArchitectureAnalyzer>();

builder.Services
    .AddMcpServer()
    .WithStdioServerTransport()
    .WithToolsFromAssembly();

using var host = builder.Build();

using (var db = host.Services
    .GetRequiredService<IDbContextFactory<ArchitectureDbContext>>()
    .CreateDbContext())
{
    await db.Database.MigrateAsync();
}

await host.RunAsync();