using Microsoft.EntityFrameworkCore;

namespace Architecture.McpServer;

public class ArchitectureDbContext : DbContext
{
    public ArchitectureDbContext(
        DbContextOptions<ArchitectureDbContext> options)
        : base(options)
    {
    }

    public DbSet<ArchitecturePattern> Patterns => Set<ArchitecturePattern>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ArchitecturePattern>()
            .HasIndex(pattern => pattern.Name)
            .IsUnique();

        modelBuilder.Entity<ArchitecturePattern>().HasData(
            new ArchitecturePattern
            {
                Id = 1,
                Name = "CQRS",
                Description = "Separates commands from queries.",
                Benefits = "Scales read and write workloads independently\n" +
                           "Optimized read models\n" +
                           "Supports Event Sourcing",
                Tradeoffs = "Higher complexity\n" +
                            "Eventual consistency\n" +
                            "Additional infrastructure"
            },
            new ArchitecturePattern
            {
                Id = 2,
                Name = "Modular Monolith",
                Description =
                    "A single deployable application organized into " +
                    "modules with clear boundaries.",
                Benefits = "Simpler deployment\n" +
                           "Clearer boundaries between modules",
                Tradeoffs = "Modules deploy together\n" +
                            "Scaling applies to the whole application"
            },
        new ArchitecturePattern
        {
            Id = 3,
            Name = "Saga",
            Description = "Coordinates a distributed business process as a sequence of local transactions, with compensating actions when needed.",
            Benefits = "Avoids a distributed transaction\nSupports long-running workflows",
            Tradeoffs = "Compensation can be complex\nIntermediate states may be visible"
        },
new ArchitecturePattern
{
    Id = 4,
    Name = "Transactional Outbox",
    Description = "Stores business changes and outgoing messages in the same database transaction for later delivery.",
    Benefits = "Avoids losing messages after a successful database commit\nImproves reliability of event publication",
    Tradeoffs = "Requires a message relay\nConsumers must handle possible duplicate messages"
},
new ArchitecturePattern
{
    Id = 5,
    Name = "Factory Method",
    Description = "Defines a method for creating objects while allowing implementations to choose the concrete type.",
    Benefits = "Reduces coupling to concrete types\nCentralizes object creation",
    Tradeoffs = "Adds indirection\nMay increase the number of types"
},
new ArchitecturePattern
{
    Id = 6,
    Name = "Microservices",
    Description = "Organizes an application as independently deployable services around business capabilities.",
    Benefits = "Independent deployment\nServices can scale separately",
    Tradeoffs = "Operational complexity\nNetwork and distributed-data challenges"
},
new ArchitecturePattern
{
    Id = 7,
    Name = "Event-Driven Architecture",
    Description = "Coordinates components through events that represent things that have happened.",
    Benefits = "Loose coupling between producers and consumers\nSupports asynchronous processing",
    Tradeoffs = "Harder end-to-end tracing\nRequires handling duplicate or delayed events"
},
new ArchitecturePattern
{
    Id = 8,
    Name = "Event Sourcing",
    Description = "Stores a sequence of events as the authoritative history of changes to state.",
    Benefits = "Provides an audit trail\nCan rebuild state from events",
    Tradeoffs = "Event schema evolution is complex\nRebuilding state can be costly"
},
new ArchitecturePattern
{
    Id = 9,
    Name = "Repository",
    Description = "Provides a collection-like abstraction for accessing domain objects from persistent storage.",
    Benefits = "Separates persistence concerns from domain logic\nCan centralize query behavior",
    Tradeoffs = "Can hide useful database capabilities\nMay duplicate an existing ORM abstraction"
},
new ArchitecturePattern
{
    Id = 10,
    Name = "Unit of Work",
    Description = "Coordinates a set of changes so they can be committed as one transaction.",
    Benefits = "Groups related changes\nMakes transaction boundaries explicit",
    Tradeoffs = "Long transactions can cause contention\nRequires careful lifetime management"
},
new ArchitecturePattern
{
    Id = 11,
    Name = "Circuit Breaker",
    Description = "Temporarily stops calls to a failing dependency to allow it time to recover.",
    Benefits = "Reduces repeated calls to a failing service\nCan limit cascading failures",
    Tradeoffs = "Requires careful thresholds\nNeeds monitoring and fallback behavior"
},
new ArchitecturePattern
{
    Id = 12,
    Name = "API Gateway",
    Description = "Provides a common entry point that routes client requests to backend services.",
    Benefits = "Centralizes routing and cross-cutting concerns\nSimplifies client access to services",
    Tradeoffs = "Can become a bottleneck\nAdds another component to operate"
},
new ArchitecturePattern
{
    Id = 13,
    Name = "Strangler Fig",
    Description = "Incrementally replaces a legacy system by routing selected functionality to a new implementation.",
    Benefits = "Supports gradual migration\nReduces risk compared with a single cutover",
    Tradeoffs = "Requires temporary integration between systems\nMigration can take a long time"
},
new ArchitecturePattern
{
    Id = 14,
    Name = "Cache-Aside",
    Description = "Loads data into a cache on demand when the application cannot find it there.",
    Benefits = "Can reduce database reads\nCaches only requested data",
    Tradeoffs = "Cached data can become stale\nRequires an expiration or invalidation strategy"
},
new ArchitecturePattern
{
    Id = 15,
    Name = "Backend for Frontend",
    Description = "Provides a backend tailored to the needs of a specific client application or interface.",
    Benefits = "Client-specific APIs\nReduces client-side aggregation",
    Tradeoffs = "Additional services to maintain\nCan duplicate logic across backends"
});
    }
}

public class ArchitecturePattern
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Benefits { get; set; } = string.Empty;
    public string Tradeoffs { get; set; } = string.Empty;
    public string? EmbeddingJson { get; set; }
    public string? EmbeddingModel { get; set; }
    public string? EmbeddingContentHash { get; set; }
}