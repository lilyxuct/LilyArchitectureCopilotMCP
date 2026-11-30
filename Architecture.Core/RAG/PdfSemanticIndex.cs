using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UglyToad.PdfPig;
using System.Globalization;

namespace Architecture.Core.Rag;

public sealed record DocumentChunk(
    string Source,
    int Page,
    int Number,
    string Text,
    float[] Vector);


public sealed record SearchHit(
    DocumentChunk Chunk,
    double Score);

public sealed class PdfSemanticIndex
{
    private readonly OllamaEmbeddingClient _embeddings;
    private readonly string _indexPath;

    private readonly IRagStore _store;

    private readonly double _minimumSimilarity;


    public PdfSemanticIndex(
    OllamaEmbeddingClient embeddings,
    IRagStore store,
    double minimumSimilarity)
    {
        if (!double.IsFinite(minimumSimilarity) ||
            minimumSimilarity < -1 ||
            minimumSimilarity > 1)
        {
            throw new ArgumentOutOfRangeException(nameof(minimumSimilarity));
        }

        _embeddings = embeddings;
        _store = store;
        _minimumSimilarity = minimumSimilarity;
    }

    public async Task<int> IndexAsync(
     string pdfPath,
     CancellationToken cancellationToken = default,
     string? originalFileName = null,
     Guid? jobId = null,
     Guid? claimToken = null)
    {
        pdfPath = Path.GetFullPath(pdfPath);

        if (!string.Equals(
            Path.GetExtension(pdfPath), ".pdf",
            StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Choose a PDF file.", nameof(pdfPath));
        }

        var chunks = new List<DocumentChunk>();

        using (var pdf = PdfDocument.Open(pdfPath))
        {
            foreach (var page in pdf.GetPages())
            {
                var words = page.Text.Split(
                    (char[]?)null,
                    StringSplitOptions.RemoveEmptyEntries);

                // 120-word chunks with 20 words of overlap, within each page.
                for (var start = 0; start < words.Length; start += 100)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    var text = string.Join(" ", words.Skip(start).Take(120));
                    var vector = await _embeddings.EmbedAsync(
                        text, false, cancellationToken);

                    if (chunks.Count > 0 &&
                        vector.Length != chunks[0].Vector.Length)
                    {
                        throw new InvalidOperationException(
                            "Embedding dimensions changed during indexing.");
                    }

                    chunks.Add(new DocumentChunk(
                        Path.GetFileName(pdfPath),
                        page.Number,
                        chunks.Count + 1,
                        text,
                        vector));

                    if (start + 120 >= words.Length)
                    {
                        break;
                    }
                }
            }
        }

        if (chunks.Count == 0)
        {
            throw new InvalidOperationException(
                "No text was extracted. Scanned PDFs require OCR.");
        }

        //Directory.CreateDirectory(Path.GetDirectoryName(_indexPath)!);

        //var temporaryPath = _indexPath + "." + Guid.NewGuid() + ".tmp";

        //try
        //{
        //    await using (var stream = File.Create(temporaryPath))
        //    {
        //        await JsonSerializer.SerializeAsync(
        //            stream,
        //            new StoredIndex(_embeddings.Model, chunks.ToArray()),
        //            cancellationToken: cancellationToken);
        //    }

        //    File.Move(temporaryPath, _indexPath, overwrite: true);
        //}
        //finally
        //{
        //    if (File.Exists(temporaryPath))
        //    {
        //        File.Delete(temporaryPath);
        //    }
        //}
                await _store.SaveDocumentAsync(
             _embeddings.Model,
             chunks,
             cancellationToken,
             originalFileName: originalFileName,
             jobId: jobId,
             claimToken: claimToken);

        return chunks.Count;
    }

    public async Task<IReadOnlyList<SearchHit>> SearchAsync(
    string query,
    int topK = 2,
    CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(query);

        if (topK <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(topK));
        }

        var queryVector = await _embeddings.EmbedAsync(
            query,
            isQuery: true,
            cancellationToken);

        var hits = await _store.SearchAsync(
         _embeddings.Model,
         queryVector,
         topK,
         cancellationToken);

            return hits
                .Where(hit => hit.Score >= _minimumSimilarity)
                .ToList();
    }

    public async Task<IReadOnlyList<SearchHit>> SearchForOwnerAsync(
    string query,
    SearchOwner owner,
    int topK = 2,
    CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(query);
        ArgumentNullException.ThrowIfNull(owner);

        if (topK <= 0)
            throw new ArgumentOutOfRangeException(nameof(topK));

        // The question uses the same embedding model as the indexed chunks.
        var queryVector = await _embeddings.EmbedAsync(
            query,
            isQuery: true,
            cancellationToken);

        var hits = await _store.SearchForOwnerAsync(
            _embeddings.Model,
            queryVector,
            topK,
            owner,
            cancellationToken);

        return hits
            .Where(hit => hit.Score >= _minimumSimilarity)
            .ToList();
    }

}