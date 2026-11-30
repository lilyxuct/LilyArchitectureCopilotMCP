using Azure.Identity;
using Azure.Search.Documents;

public static class AzureSearchClientFactory
{
    public static SearchClient Create(IConfiguration configuration)
    {
        var endpointText = configuration["AzureAiSearch:Endpoint"];
        var indexName = configuration["AzureAiSearch:IndexName"];

        if (!Uri.TryCreate(endpointText, UriKind.Absolute, out var endpoint) ||
            endpoint.Scheme != Uri.UriSchemeHttps)
        {
            throw new InvalidOperationException(
                "Configure AzureAiSearch:Endpoint as an HTTPS URL.");
        }

        if (string.IsNullOrWhiteSpace(indexName))
        {
            throw new InvalidOperationException(
                "Configure AzureAiSearch:IndexName.");
        }

        // Uses your local Azure identity during development.
        // In Azure, it can use a configured managed identity.
        var credential = new DefaultAzureCredential();

        return new SearchClient(endpoint, indexName, credential);
    }
}
