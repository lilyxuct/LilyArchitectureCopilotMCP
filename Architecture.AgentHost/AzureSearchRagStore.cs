using Architecture.Core.Rag;
using Azure.Search.Documents;
using Azure.Search.Documents.Models;

public sealed class AzureSearchRagStore : IRagStore
{
    private readonly SearchClient _search;
    private readonly DocumentJobStore _jobs;

    public AzureSearchRagStore(
        SearchClient search,
        DocumentJobStore jobs)
    {
        _search = search;
        _jobs = jobs;
    }

    public async Task SaveDocumentAsync(
        string model,
        IReadOnlyList<DocumentChunk> chunks,
        CancellationToken cancellationToken = default,
        string? originalFileName = null,
        Guid? jobId = null,
        Guid? claimToken = null)
    {
        if (jobId is not Guid currentJobId ||
            claimToken is not Guid currentClaimToken)
        {
            throw new ArgumentException(
                "Azure indexing requires a job ID and claim token.");
        }

        if (chunks.Count == 0)
        {
            throw new ArgumentException(
                "No chunks to save.",
                nameof(chunks));
        }

        var fileName = string.IsNullOrWhiteSpace(originalFileName)
            ? chunks[0].Source
            : originalFileName;

        var documents = chunks.Select(chunk => new SearchDocument
        {
            // Different attempts cannot overwrite one another's chunks.
            ["id"] = $"{currentJobId:N}-{currentClaimToken:N}-{chunk.Number:D6}",
            ["jobId"] = currentJobId.ToString("N"),
            ["attemptId"] = currentClaimToken.ToString("N"),
            ["embeddingModel"] = model,
            ["fileName"] = fileName,
            ["page"] = chunk.Page,
            ["chunkNumber"] = chunk.Number,
            ["content"] = chunk.Text,
            ["embedding"] = chunk.Vector
        }).ToList();

        for (var offset = 0; offset < documents.Count; offset += 500)
        {
            var batchDocuments = documents
                .Skip(offset)
                .Take(500)
                .ToList();

            var batch = IndexDocumentsBatch.Upload(batchDocuments);

            var response = await _search.IndexDocumentsAsync(
                batch,
                cancellationToken: cancellationToken);

            var failed = response.Value.Results
                .Where(result => !result.Succeeded)
                .ToList();

            if (failed.Count > 0)
            {
                throw new InvalidOperationException(
                    $"Azure AI Search failed to index {failed.Count} chunks. " +
                    string.Join(
                        "; ",
                        failed.Select(result => result.ErrorMessage)));
            }
        }

        // Make this attempt eligible for search only after all writes succeed.
        await _jobs.CompleteClaimAsync(
            currentJobId,
            currentClaimToken,
            chunks.Count,
            cancellationToken);
    }

    // Azure searches must have an authenticated owner.
    public Task<IReadOnlyList<SearchHit>> SearchAsync(
        string model,
        float[] queryVector,
        int topK,
        CancellationToken cancellationToken = default)
    {
        throw new InvalidOperationException(
            "Azure PDF search requires an authenticated owner.");
    }

    public async Task<IReadOnlyList<SearchHit>> SearchForOwnerAsync(
        string model,
        float[] queryVector,
        int topK,
        SearchOwner owner,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(owner);

        if (queryVector.Length == 0)
        {
            throw new ArgumentException(
                "Query vector is empty.",
                nameof(queryVector));
        }

        if (topK <= 0)
            throw new ArgumentOutOfRangeException(nameof(topK));

        // PostgreSQL identifies this owner's completed Azure attempts.
        var attempts = await _jobs.GetCompletedAzureAttemptsAsync(
            owner,
            cancellationToken);

        if (attempts.Count == 0)
            return Array.Empty<SearchHit>();

        var attemptIds = string.Join(
            ",",
            attempts.Select(id => id.ToString("N")));

        var vectorQuery = new VectorizedQuery(queryVector.AsMemory())
        {
            KNearestNeighborsCount = topK
        };

        vectorQuery.Fields.Add("embedding");

        var options = new SearchOptions
        {
            Size = topK,

            // Filter before ranking so other users' chunks are not candidates.
            Filter =
                $"embeddingModel eq '{model.Replace("'", "''")}' and " +
                $"search.in(attemptId, '{attemptIds}', ',')",

            VectorSearch = new VectorSearchOptions
            {
                FilterMode = VectorFilterMode.PreFilter
            }
        };

        options.VectorSearch.Queries.Add(vectorQuery);
        options.Select.Add("fileName");
        options.Select.Add("page");
        options.Select.Add("chunkNumber");
        options.Select.Add("content");

        var response = await _search.SearchAsync<SearchDocument>(
            searchText: null,
            options: options,
            cancellationToken: cancellationToken);

        var hits = new List<SearchHit>();

        await foreach (var result in response.Value.GetResultsAsync())
        {
            if (result.Score is not double azureScore || azureScore <= 0)
            {
                throw new InvalidOperationException(
                    "Azure AI Search returned an invalid vector score.");
            }

            // Convert Azure's cosine score back to cosine similarity.
            var cosineSimilarity = Math.Clamp(
                2.0 - (1.0 / azureScore),
                -1.0,
                1.0);

            var document = result.Document;

            var fileName = document["fileName"] as string
                ?? throw new InvalidOperationException(
                    "Search result has no filename.");

            var content = document["content"] as string
                ?? throw new InvalidOperationException(
                    "Search result has no content.");

            var chunk = new DocumentChunk(
                fileName,
                Convert.ToInt32(document["page"]),
                Convert.ToInt32(document["chunkNumber"]),
                content,
                Array.Empty<float>());

            hits.Add(new SearchHit(chunk, cosineSimilarity));
        }

        return hits;
    }
}