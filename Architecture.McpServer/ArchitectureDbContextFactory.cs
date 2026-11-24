using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using System;
using System.IO;

namespace Architecture.McpServer;

public class ArchitectureDbContextFactory
    : IDesignTimeDbContextFactory<ArchitectureDbContext>
{
    public ArchitectureDbContext CreateDbContext(string[] args)
    {
        var dataDirectory = Path.Combine(
            Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData),
            "ArchitectureCopilot");

        Directory.CreateDirectory(dataDirectory);

        var connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(dataDirectory, "architecture.db")
        }.ToString();

        var options = new DbContextOptionsBuilder<ArchitectureDbContext>()
            .UseSqlite(connectionString)
            .Options;

        return new ArchitectureDbContext(options);
    }
}