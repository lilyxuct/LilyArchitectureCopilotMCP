using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Architecture.Core.Rag;

// A backend stores indexed chunks and searches their vectors.
public interface IRagStore
{
    Task SaveDocumentAsync(
        string model,
        IReadOnlyList<DocumentChunk> chunks,
        CancellationToken cancellationToken = default,
        string? originalFileName = null,
        Guid? jobId = null,
        Guid? claimToken = null);

    Task<IReadOnlyList<SearchHit>> SearchAsync(
        string model,
        float[] queryVector,
        int topK,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<SearchHit>> SearchForOwnerAsync(
    string model,
    float[] queryVector,
    int topK,
    SearchOwner owner,
    CancellationToken cancellationToken = default);
}