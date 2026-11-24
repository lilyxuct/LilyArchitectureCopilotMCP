using Architecture.Core.Services;
using Architecture.McpServer;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Server;
using System;
using System.IO;

var builder = Host.CreateApplicationBuilder(args);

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

builder.Services.AddSingleton<
    IArchitectureAnalyzer, ArchitectureAnalyzer>();

builder.Services
    .AddMcpServer()
    .WithStdioServerTransport()
    .WithToolsFromAssembly();

using var host = builder.Build();

// Create and seed the database on first run.
//using (var scope = host.Services.CreateScope())
//{
//    var factory = scope.ServiceProvider
//        .GetRequiredService<IDbContextFactory<ArchitectureDbContext>>();

//    using var db = factory.CreateDbContext();
//    db.Database.EnsureCreated();
//}

await host.RunAsync();