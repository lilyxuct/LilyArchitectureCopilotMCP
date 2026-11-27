using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Architecture.McpServer.Migrations;

/// <inheritdoc />
public partial class _20261126141557_AddPatternEmbeddings : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "EmbeddingContentHash",
            table: "Patterns",
            type: "TEXT",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "EmbeddingJson",
            table: "Patterns",
            type: "TEXT",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "EmbeddingModel",
            table: "Patterns",
            type: "TEXT",
            nullable: true);

        migrationBuilder.UpdateData(
            table: "Patterns",
            keyColumn: "Id",
            keyValue: 1,
            columns: new[] { "EmbeddingContentHash", "EmbeddingJson", "EmbeddingModel" },
            values: new object[] { null, null, null });

        migrationBuilder.UpdateData(
            table: "Patterns",
            keyColumn: "Id",
            keyValue: 2,
            columns: new[] { "EmbeddingContentHash", "EmbeddingJson", "EmbeddingModel" },
            values: new object[] { null, null, null });

        migrationBuilder.UpdateData(
            table: "Patterns",
            keyColumn: "Id",
            keyValue: 3,
            columns: new[] { "EmbeddingContentHash", "EmbeddingJson", "EmbeddingModel" },
            values: new object[] { null, null, null });

        migrationBuilder.UpdateData(
            table: "Patterns",
            keyColumn: "Id",
            keyValue: 4,
            columns: new[] { "EmbeddingContentHash", "EmbeddingJson", "EmbeddingModel" },
            values: new object[] { null, null, null });

        migrationBuilder.UpdateData(
            table: "Patterns",
            keyColumn: "Id",
            keyValue: 5,
            columns: new[] { "EmbeddingContentHash", "EmbeddingJson", "EmbeddingModel" },
            values: new object[] { null, null, null });

        migrationBuilder.UpdateData(
            table: "Patterns",
            keyColumn: "Id",
            keyValue: 6,
            columns: new[] { "EmbeddingContentHash", "EmbeddingJson", "EmbeddingModel" },
            values: new object[] { null, null, null });

        migrationBuilder.UpdateData(
            table: "Patterns",
            keyColumn: "Id",
            keyValue: 7,
            columns: new[] { "EmbeddingContentHash", "EmbeddingJson", "EmbeddingModel" },
            values: new object[] { null, null, null });

        migrationBuilder.UpdateData(
            table: "Patterns",
            keyColumn: "Id",
            keyValue: 8,
            columns: new[] { "EmbeddingContentHash", "EmbeddingJson", "EmbeddingModel" },
            values: new object[] { null, null, null });

        migrationBuilder.UpdateData(
            table: "Patterns",
            keyColumn: "Id",
            keyValue: 9,
            columns: new[] { "EmbeddingContentHash", "EmbeddingJson", "EmbeddingModel" },
            values: new object[] { null, null, null });

        migrationBuilder.UpdateData(
            table: "Patterns",
            keyColumn: "Id",
            keyValue: 10,
            columns: new[] { "EmbeddingContentHash", "EmbeddingJson", "EmbeddingModel" },
            values: new object[] { null, null, null });

        migrationBuilder.UpdateData(
            table: "Patterns",
            keyColumn: "Id",
            keyValue: 11,
            columns: new[] { "EmbeddingContentHash", "EmbeddingJson", "EmbeddingModel" },
            values: new object[] { null, null, null });

        migrationBuilder.UpdateData(
            table: "Patterns",
            keyColumn: "Id",
            keyValue: 12,
            columns: new[] { "EmbeddingContentHash", "EmbeddingJson", "EmbeddingModel" },
            values: new object[] { null, null, null });

        migrationBuilder.UpdateData(
            table: "Patterns",
            keyColumn: "Id",
            keyValue: 13,
            columns: new[] { "EmbeddingContentHash", "EmbeddingJson", "EmbeddingModel" },
            values: new object[] { null, null, null });

        migrationBuilder.UpdateData(
            table: "Patterns",
            keyColumn: "Id",
            keyValue: 14,
            columns: new[] { "EmbeddingContentHash", "EmbeddingJson", "EmbeddingModel" },
            values: new object[] { null, null, null });

        migrationBuilder.UpdateData(
            table: "Patterns",
            keyColumn: "Id",
            keyValue: 15,
            columns: new[] { "EmbeddingContentHash", "EmbeddingJson", "EmbeddingModel" },
            values: new object[] { null, null, null });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "EmbeddingContentHash",
            table: "Patterns");

        migrationBuilder.DropColumn(
            name: "EmbeddingJson",
            table: "Patterns");

        migrationBuilder.DropColumn(
            name: "EmbeddingModel",
            table: "Patterns");
    }
}
