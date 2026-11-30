using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Npgsql;

namespace Architecture.Core.Rag;

public sealed class PostgresRagStore: IRagStore
{
    private readonly string _connectionString;

    public PostgresRagStore(string connectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        _connectionString = connectionString;
    }

    public async Task SaveDocumentAsync(
     string model,
     IReadOnlyList<DocumentChunk> chunks,
     CancellationToken cancellationToken = default,
     string? originalFileName = null,
      Guid? jobId = null,
    Guid? claimToken = null)
    {
        if (jobId.HasValue != claimToken.HasValue)
        {
            throw new ArgumentException(
                "A job ID and claim token must be supplied together.");
        }
        if (chunks.Count == 0)
        {
            throw new ArgumentException("No chunks to save.", nameof(chunks));
        }

        var source = chunks[0].Source;
        var dimensions = chunks[0].Vector.Length;

        if (dimensions == 0 ||
            chunks.Any(chunk =>
                chunk.Source != source ||
                chunk.Vector.Length != dimensions))
        {
            throw new ArgumentException(
                "Chunks must belong to one document and have matching dimensions.",
                nameof(chunks));
        }

        await using var connection =
            new NpgsqlConnection(_connectionString);

        await connection.OpenAsync(cancellationToken);

        await using var transaction =
            await connection.BeginTransactionAsync(cancellationToken);

        // The settings row also serializes concurrent indexing operations.
        await using (var insertSettings = new NpgsqlCommand(
            """
            INSERT INTO rag_index_settings (id, embedding_model, dimensions)
            VALUES (1, @model, @dimensions)
            ON CONFLICT (id) DO NOTHING;
            """,
            connection,
            transaction))
        {
            insertSettings.Parameters.AddWithValue("model", model);
            insertSettings.Parameters.AddWithValue("dimensions", dimensions);
            await insertSettings.ExecuteNonQueryAsync(cancellationToken);
        }

        await using (var checkSettings = new NpgsqlCommand(
            """
            SELECT embedding_model, dimensions
            FROM rag_index_settings
            WHERE id = 1
            FOR UPDATE;
            """,
            connection,
            transaction))
        await using (var reader =
            await checkSettings.ExecuteReaderAsync(cancellationToken))
        {
            if (!await reader.ReadAsync(cancellationToken) ||
                reader.GetString(0) != model ||
                reader.GetInt32(1) != dimensions)
            {
                throw new InvalidOperationException(
                    "The stored embedding model or dimensions do not match. " +
                    "Rebuild the complete index before changing models.");
            }
        }

        long documentId;

        await using (var upsertDocument = new NpgsqlCommand(
            """
            INSERT INTO rag_documents (source_name, original_name, job_id)
            VALUES (@source, @originalName, @jobId)
            ON CONFLICT (source_name)
            DO UPDATE SET
                indexed_at = now(),
                original_name = COALESCE(
                    EXCLUDED.original_name, rag_documents.original_name),
                job_id = EXCLUDED.job_id
            RETURNING id;
            """,
            connection,
            transaction))
        {
            upsertDocument.Parameters.AddWithValue("source", source);

            upsertDocument.Parameters.AddWithValue(
            "originalName",
            NpgsqlTypes.NpgsqlDbType.Text,
            (object?)originalFileName ?? DBNull.Value);

            // Worker-indexed documents are linked to their job.
            // The older standalone host can still index without a job.
            upsertDocument.Parameters.AddWithValue(
                "jobId",
                NpgsqlTypes.NpgsqlDbType.Uuid,
                (object?)jobId ?? DBNull.Value);

            documentId = (long)(await upsertDocument.ExecuteScalarAsync(
                cancellationToken)
                ?? throw new InvalidOperationException(
                    "Could not save the document."));
        }

        await using (var deleteChunks = new NpgsqlCommand(
            "DELETE FROM rag_chunks WHERE document_id = @documentId;",
            connection,
            transaction))
        {
            deleteChunks.Parameters.AddWithValue("documentId", documentId);
            await deleteChunks.ExecuteNonQueryAsync(cancellationToken);
        }

        foreach (var chunk in chunks)
        {
            await using var insertChunk = new NpgsqlCommand(
                """
                INSERT INTO rag_chunks
                    (document_id, page_number, chunk_number, content, embedding)
                VALUES
                    (@documentId, @page, @number, @content,
                     CAST(@embedding AS vector));
                """,
                connection,
                transaction);

            insertChunk.Parameters.AddWithValue("documentId", documentId);
            insertChunk.Parameters.AddWithValue("page", chunk.Page);
            insertChunk.Parameters.AddWithValue("number", chunk.Number);
            insertChunk.Parameters.AddWithValue("content", chunk.Text);
            insertChunk.Parameters.AddWithValue(
                "embedding", FormatVector(chunk.Vector));

            await insertChunk.ExecuteNonQueryAsync(cancellationToken);
        }

        // After every chunk is inserted, validate the claim and mark the job
        // completed within the same transaction.
        if (jobId is Guid currentJobId &&
        claimToken is Guid currentClaimToken)
        {
            // Complete only if this worker still owns an unexpired claim.
            // If it doesn't, throw so the transaction rolls back its chunk writes.
            await using var completeJob = new NpgsqlCommand(
                         """
                    UPDATE document_index_jobs
                    SET status = 'completed',
                        chunk_count = @chunkCount,
                        completed_at = now(),
                        updated_at = now(),
                        claim_token = NULL,
                        claim_expires_at = NULL,
                        last_error = NULL
                    WHERE job_id = @jobId
                      AND status = 'processing'
                      AND claim_token = @claimToken
                      AND claim_expires_at > now()
                    RETURNING job_id;
                    """,
             connection,
             transaction);

            completeJob.Parameters.AddWithValue("jobId", currentJobId);
            completeJob.Parameters.AddWithValue("claimToken", currentClaimToken);
            completeJob.Parameters.AddWithValue("chunkCount", chunks.Count);

            var completedJob = await completeJob.ExecuteScalarAsync(cancellationToken);

            if (completedJob is null)
            {
                throw new InvalidOperationException(
                    $"Job {currentJobId} no longer has a valid claim.");
            }

            // Keep the lifecycle history in the same transaction as completion.
            await using var completedEvent = new NpgsqlCommand(
                """
                INSERT INTO document_index_job_events (job_id, event_type)
                VALUES (@jobId, 'completed');
                """,
                        connection,
                        transaction);

            completedEvent.Parameters.AddWithValue("jobId", currentJobId);
            await completedEvent.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }


    // Retained for the trusted standalone host.
    public Task<IReadOnlyList<SearchHit>> SearchAsync(
        string model,
        float[] queryVector,
        int topK,
        CancellationToken cancellationToken = default)
    {
        return SearchInternalAsync(
            model, queryVector, topK, owner: null, cancellationToken);
    }

    // Used by the authenticated web API.
    public Task<IReadOnlyList<SearchHit>> SearchForOwnerAsync(
        string model,
        float[] queryVector,
        int topK,
        SearchOwner owner,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(owner);

        return SearchInternalAsync(
            model, queryVector, topK, owner, cancellationToken);
    }



    private async Task<IReadOnlyList<SearchHit>> SearchInternalAsync(
         string model,
         float[] queryVector,
         int topK,
         SearchOwner? owner,
         CancellationToken cancellationToken)

    {
        await using var connection =
            new NpgsqlConnection(_connectionString);

        await connection.OpenAsync(cancellationToken);

        await using (var settings = new NpgsqlCommand(
            """
            SELECT embedding_model, dimensions
            FROM rag_index_settings
            WHERE id = 1;
            """,
            connection))
        await using (var reader =
            await settings.ExecuteReaderAsync(cancellationToken))
        {
            if (!await reader.ReadAsync(cancellationToken))
            {
                throw new InvalidOperationException(
                    "No documents are indexed. Index a PDF first.");
            }

            if (reader.GetString(0) != model ||
                reader.GetInt32(1) != queryVector.Length)
            {
                throw new InvalidOperationException(
                    "The query embedding model or dimensions do not match " +
                    "the stored index.");
            }
        }

        // The web path filters owned, completed jobs before LIMIT.
        // Standalone-host searches retain their existing behavior.
        var ownerFilter = owner is null
            ? ""
            : """
      JOIN document_index_jobs j ON j.job_id = d.job_id
      WHERE j.owner_tenant_id = @tenantId
        AND j.owner_object_id = @objectId
        AND j.search_backend = 'Postgres'
        AND j.status = 'completed'
      """;

        await using var search = new NpgsqlCommand(
            $"""
    SELECT COALESCE(d.original_name, d.source_name),
           c.page_number, c.chunk_number, c.content,
           c.embedding::text,
           (1 - (c.embedding <=> CAST(@embedding AS vector)))
               ::double precision AS similarity
    FROM rag_chunks c
    JOIN rag_documents d ON d.id = c.document_id
    {ownerFilter}
    ORDER BY c.embedding <=> CAST(@embedding AS vector)
    LIMIT @topK;
    """,
            connection);

        if (owner is not null)
        {
            search.Parameters.AddWithValue("tenantId", owner.TenantId);
            search.Parameters.AddWithValue("objectId", owner.ObjectId);
        }

        search.Parameters.AddWithValue(
            "embedding", FormatVector(queryVector));
        search.Parameters.AddWithValue("topK", topK);

        var hits = new List<SearchHit>();

        await using var results =
            await search.ExecuteReaderAsync(cancellationToken);

        while (await results.ReadAsync(cancellationToken))
        {
            var chunk = new DocumentChunk(
                results.GetString(0),
                results.GetInt32(1),
                results.GetInt32(2),
                results.GetString(3),
                ParseVector(results.GetString(4)));

            hits.Add(new SearchHit(chunk, results.GetDouble(5)));
        }

        return hits;
    }

    private static string FormatVector(float[] vector)
    {
        return "[" + string.Join(
            ",",
            vector.Select(value =>
                value.ToString("R", CultureInfo.InvariantCulture))) + "]";
    }

    private static float[] ParseVector(string text)
    {
        if (!text.StartsWith("[") || !text.EndsWith("]"))
        {
            throw new InvalidDataException("Invalid stored vector.");
        }

        return text[1..^1]
            .Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(value => float.Parse(value, CultureInfo.InvariantCulture))
            .ToArray();
    }
}