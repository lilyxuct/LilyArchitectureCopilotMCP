using Architecture.Core.Rag;

public sealed class PdfIndexRegistry
{
    private readonly PdfSemanticIndex _postgres;
    private readonly Lazy<PdfSemanticIndex> _azure;

    public PdfIndexRegistry(
        string connectionString,
        HttpClient http,
        double minimumSimilarity,
        IConfiguration configuration,
        DocumentJobStore jobs)
    {
        var embeddings = new OllamaEmbeddingClient(http);

        _postgres = new PdfSemanticIndex(
            embeddings,
            new PostgresRagStore(connectionString),
            minimumSimilarity);

        // Creating the Azure client is delayed until an Azure job or query
        // needs it, so PostgreSQL mode doesn't require Azure connectivity.
        _azure = new Lazy<PdfSemanticIndex>(() =>
            new PdfSemanticIndex(
                embeddings,
                new AzureSearchRagStore(
                    AzureSearchClientFactory.Create(configuration),
                    jobs),
                minimumSimilarity));
    }

    public PdfSemanticIndex Get(string backend) => backend switch
    {
        "Postgres" => _postgres,
        "AzureAiSearch" => _azure.Value,
        _ => throw new InvalidOperationException(
            $"Unsupported PDF search backend: {backend}")
    };
}