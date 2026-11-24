using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Architecture.McpServer.Migrations;

/// <inheritdoc />
public partial class _20261124145548_SeedAdditionalPatterns : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.InsertData(
            table: "Patterns",
            columns: new[] { "Id", "Benefits", "Description", "Name", "Tradeoffs" },
            values: new object[,]
            {
                { 3, "Avoids a distributed transaction\nSupports long-running workflows", "Coordinates a distributed business process as a sequence of local transactions, with compensating actions when needed.", "Saga", "Compensation can be complex\nIntermediate states may be visible" },
                { 4, "Avoids losing messages after a successful database commit\nImproves reliability of event publication", "Stores business changes and outgoing messages in the same database transaction for later delivery.", "Transactional Outbox", "Requires a message relay\nConsumers must handle possible duplicate messages" },
                { 5, "Reduces coupling to concrete types\nCentralizes object creation", "Defines a method for creating objects while allowing implementations to choose the concrete type.", "Factory Method", "Adds indirection\nMay increase the number of types" },
                { 6, "Independent deployment\nServices can scale separately", "Organizes an application as independently deployable services around business capabilities.", "Microservices", "Operational complexity\nNetwork and distributed-data challenges" },
                { 7, "Loose coupling between producers and consumers\nSupports asynchronous processing", "Coordinates components through events that represent things that have happened.", "Event-Driven Architecture", "Harder end-to-end tracing\nRequires handling duplicate or delayed events" },
                { 8, "Provides an audit trail\nCan rebuild state from events", "Stores a sequence of events as the authoritative history of changes to state.", "Event Sourcing", "Event schema evolution is complex\nRebuilding state can be costly" },
                { 9, "Separates persistence concerns from domain logic\nCan centralize query behavior", "Provides a collection-like abstraction for accessing domain objects from persistent storage.", "Repository", "Can hide useful database capabilities\nMay duplicate an existing ORM abstraction" },
                { 10, "Groups related changes\nMakes transaction boundaries explicit", "Coordinates a set of changes so they can be committed as one transaction.", "Unit of Work", "Long transactions can cause contention\nRequires careful lifetime management" },
                { 11, "Reduces repeated calls to a failing service\nCan limit cascading failures", "Temporarily stops calls to a failing dependency to allow it time to recover.", "Circuit Breaker", "Requires careful thresholds\nNeeds monitoring and fallback behavior" },
                { 12, "Centralizes routing and cross-cutting concerns\nSimplifies client access to services", "Provides a common entry point that routes client requests to backend services.", "API Gateway", "Can become a bottleneck\nAdds another component to operate" },
                { 13, "Supports gradual migration\nReduces risk compared with a single cutover", "Incrementally replaces a legacy system by routing selected functionality to a new implementation.", "Strangler Fig", "Requires temporary integration between systems\nMigration can take a long time" },
                { 14, "Can reduce database reads\nCaches only requested data", "Loads data into a cache on demand when the application cannot find it there.", "Cache-Aside", "Cached data can become stale\nRequires an expiration or invalidation strategy" },
                { 15, "Client-specific APIs\nReduces client-side aggregation", "Provides a backend tailored to the needs of a specific client application or interface.", "Backend for Frontend", "Additional services to maintain\nCan duplicate logic across backends" }
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DeleteData(
            table: "Patterns",
            keyColumn: "Id",
            keyValue: 3);

        migrationBuilder.DeleteData(
            table: "Patterns",
            keyColumn: "Id",
            keyValue: 4);

        migrationBuilder.DeleteData(
            table: "Patterns",
            keyColumn: "Id",
            keyValue: 5);

        migrationBuilder.DeleteData(
            table: "Patterns",
            keyColumn: "Id",
            keyValue: 6);

        migrationBuilder.DeleteData(
            table: "Patterns",
            keyColumn: "Id",
            keyValue: 7);

        migrationBuilder.DeleteData(
            table: "Patterns",
            keyColumn: "Id",
            keyValue: 8);

        migrationBuilder.DeleteData(
            table: "Patterns",
            keyColumn: "Id",
            keyValue: 9);

        migrationBuilder.DeleteData(
            table: "Patterns",
            keyColumn: "Id",
            keyValue: 10);

        migrationBuilder.DeleteData(
            table: "Patterns",
            keyColumn: "Id",
            keyValue: 11);

        migrationBuilder.DeleteData(
            table: "Patterns",
            keyColumn: "Id",
            keyValue: 12);

        migrationBuilder.DeleteData(
            table: "Patterns",
            keyColumn: "Id",
            keyValue: 13);

        migrationBuilder.DeleteData(
            table: "Patterns",
            keyColumn: "Id",
            keyValue: 14);

        migrationBuilder.DeleteData(
            table: "Patterns",
            keyColumn: "Id",
            keyValue: 15);
    }
}
