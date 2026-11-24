using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Architecture.McpServer.Migrations;

/// <inheritdoc />
public partial class _20261124143747_InitialCreate : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Patterns",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                Name = table.Column<string>(type: "TEXT", nullable: false),
                Description = table.Column<string>(type: "TEXT", nullable: false),
                Benefits = table.Column<string>(type: "TEXT", nullable: false),
                Tradeoffs = table.Column<string>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Patterns", x => x.Id);
            });

        migrationBuilder.InsertData(
            table: "Patterns",
            columns: new[] { "Id", "Benefits", "Description", "Name", "Tradeoffs" },
            values: new object[,]
            {
                { 1, "Scales read and write workloads independently\nOptimized read models\nSupports Event Sourcing", "Separates commands from queries.", "CQRS", "Higher complexity\nEventual consistency\nAdditional infrastructure" },
                { 2, "Simpler deployment\nClearer boundaries between modules", "A single deployable application organized into modules with clear boundaries.", "Modular Monolith", "Modules deploy together\nScaling applies to the whole application" }
            });

        migrationBuilder.CreateIndex(
            name: "IX_Patterns_Name",
            table: "Patterns",
            column: "Name",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "Patterns");
    }
}
