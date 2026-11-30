using Architecture.Core.Rag;
using Npgsql;
using Architecture.Core.Rag;

public sealed class DocumentJobStore
{
    private readonly string _connectionString;

    public sealed record DocumentJobDetails(
    Guid JobId,
    string OriginalFilename,
    string BlobName,
    string Status,
    int? ChunkCount,
    string SearchBackend);

    public sealed record DocumentJobEvent(
    long EventId,
    string EventType,
    string? Details,
    DateTime OccurredAt);

    public sealed record UploadReservation(Guid JobId, bool IsNew);

    public DocumentJobStore(string connectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        _connectionString = connectionString;
    }

    // Create the job before starting the Blob Storage upload.
    public async Task CreateUploadingAsync(
        Guid jobId,
        string originalFilename,
        string blobName,
        CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);

        await using var transaction =
            await connection.BeginTransactionAsync(cancellationToken);

        await using (var command = new NpgsqlCommand(
            """
            INSERT INTO document_index_jobs
                (job_id, original_filename, blob_name, status)
            VALUES
                (@jobId, @filename, @blobName, 'uploading');
            """,
            connection,
            transaction))
        {
            command.Parameters.AddWithValue("jobId", jobId);
            command.Parameters.AddWithValue("filename", originalFilename);
            command.Parameters.AddWithValue("blobName", blobName);

            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        await AddEventAsync(
            connection, transaction, jobId, "uploading", cancellationToken);

        await transaction.CommitAsync(cancellationToken);
    }

    // After the blob is uploaded, record the queued state and outbox entry
    // together. The dispatcher will publish the message later.
    public async Task MarkQueuedAsync(
        Guid jobId,
        CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);

        await using var transaction =
            await connection.BeginTransactionAsync(cancellationToken);

        await using (var command = new NpgsqlCommand(
            """
            UPDATE document_index_jobs
            SET status = 'queued',
                updated_at = now()
            WHERE job_id = @jobId AND status = 'uploading';
            """,
            connection,
            transaction))
        {
            command.Parameters.AddWithValue("jobId", jobId);

            if (await command.ExecuteNonQueryAsync(cancellationToken) != 1)
            {
                throw new InvalidOperationException(
                    $"Job {jobId} was not found or is not uploading.");
            }
        }

        await using (var command = new NpgsqlCommand(
            """
            INSERT INTO document_index_outbox (job_id)
            VALUES (@jobId);
            """,
            connection,
            transaction))
        {
            command.Parameters.AddWithValue("jobId", jobId);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        await AddEventAsync(
            connection, transaction, jobId, "queued", cancellationToken);

        await transaction.CommitAsync(cancellationToken);
    }

    private static async Task AddEventAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        Guid jobId,
        string eventType,
        CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(
            """
            INSERT INTO document_index_job_events (job_id, event_type)
            VALUES (@jobId, @eventType);
            """,
            connection,
            transaction);

        command.Parameters.AddWithValue("jobId", jobId);
        command.Parameters.AddWithValue("eventType", eventType);

        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    // Atomically claim a queued job, or reclaim it if its previous worker's
    // lease expired. The claim token fences off any stale worker.
    public async Task<Guid?> TryClaimAsync(
        Guid jobId,
        TimeSpan leaseDuration,
        CancellationToken cancellationToken)
    {
        if (leaseDuration <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(leaseDuration));

        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var transaction =
            await connection.BeginTransactionAsync(cancellationToken);

        Guid? claimToken;

        await using (var command = new NpgsqlCommand(
            """
        UPDATE document_index_jobs
        SET status = 'processing',
            claim_token = @claimToken,
            claim_expires_at = now() + @lease,
            attempt_count = attempt_count + 1,
            updated_at = now(),
            last_error = NULL
        WHERE job_id = @jobId
          AND (
              status = 'queued'
              OR (status = 'processing' AND claim_expires_at <= now())
          )
        RETURNING claim_token;
        """,
            connection,
            transaction))
        {
            claimToken = Guid.NewGuid();

            command.Parameters.AddWithValue("jobId", jobId);
            command.Parameters.AddWithValue("claimToken", claimToken.Value);
            command.Parameters.AddWithValue("lease", leaseDuration);

            var result = await command.ExecuteScalarAsync(cancellationToken);
            claimToken = result is Guid token ? token : null;
        }

        if (claimToken is not null)
        {
            await using var eventCommand = new NpgsqlCommand(
                """
            INSERT INTO document_index_job_events (job_id, event_type)
            VALUES (@jobId, 'processing');
            """,
                connection,
                transaction);

            eventCommand.Parameters.AddWithValue("jobId", jobId);
            await eventCommand.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return claimToken;
    }

    // Extend a live claim while a long PDF is being embedded.
    public async Task<bool> RenewClaimAsync(
        Guid jobId,
        Guid claimToken,
        TimeSpan leaseDuration,
        CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);

        await using var command = new NpgsqlCommand(
            """
        UPDATE document_index_jobs
        SET claim_expires_at = now() + @lease,
            updated_at = now()
        WHERE job_id = @jobId
          AND status = 'processing'
          AND claim_token = @claimToken
          AND claim_expires_at > now();
        """,
            connection);

        command.Parameters.AddWithValue("jobId", jobId);
        command.Parameters.AddWithValue("claimToken", claimToken);
        command.Parameters.AddWithValue("lease", leaseDuration);

        return await command.ExecuteNonQueryAsync(cancellationToken) == 1;
    }

    // Mark a job failed only if this worker still owns its claim.
    public async Task<bool> FailClaimAsync(
        Guid jobId,
        Guid claimToken,
        string error,
        CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var transaction =
            await connection.BeginTransactionAsync(cancellationToken);

        await using var command = new NpgsqlCommand(
            """
        UPDATE document_index_jobs
        SET status = 'failed',
            claim_token = NULL,
            claim_expires_at = NULL,
            last_error = @error,
            updated_at = now()
        WHERE job_id = @jobId
          AND status = 'processing'
          AND claim_token = @claimToken;
        """,
            connection,
            transaction);

        command.Parameters.AddWithValue("jobId", jobId);
        command.Parameters.AddWithValue("claimToken", claimToken);
        command.Parameters.AddWithValue("error", error);

        var updated = await command.ExecuteNonQueryAsync(cancellationToken) == 1;

        if (updated)
        {
            await using var eventCommand = new NpgsqlCommand(
                """
            INSERT INTO document_index_job_events
                (job_id, event_type, details)
            VALUES (@jobId, 'failed', @error);
            """,
                connection,
                transaction);

            eventCommand.Parameters.AddWithValue("jobId", jobId);
            eventCommand.Parameters.AddWithValue("error", error);
            await eventCommand.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return updated;
    }

    // Azure Search and PostgreSQL cannot share a transaction.
    // Complete the job only if this worker still owns a live claim.
    public async Task CompleteClaimAsync(
        Guid jobId,
        Guid claimToken,
        int chunkCount,
        CancellationToken cancellationToken)
    {
        if (chunkCount <= 0)
            throw new ArgumentOutOfRangeException(nameof(chunkCount));

        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);

        await using var transaction =
            await connection.BeginTransactionAsync(cancellationToken);

        await using var command = new NpgsqlCommand(
            """
        UPDATE document_index_jobs
        SET status = 'completed',
            chunk_count = @chunkCount,
            completed_at = now(),
            updated_at = now(),
            completed_attempt_id = @claimToken,
            claim_token = NULL,
            claim_expires_at = NULL,
            last_error = NULL
        WHERE job_id = @jobId
        AND search_backend = 'AzureAiSearch'
          AND status = 'processing'
          AND claim_token = @claimToken
          AND claim_expires_at > now()
        RETURNING job_id;
        """,
            connection,
            transaction);

        command.Parameters.AddWithValue("jobId", jobId);
        command.Parameters.AddWithValue("claimToken", claimToken);
        command.Parameters.AddWithValue("chunkCount", chunkCount);

        if (await command.ExecuteScalarAsync(cancellationToken) is null)
        {
            throw new InvalidOperationException(
                $"Job {jobId} no longer has a valid claim.");
        }

        await AddEventAsync(
            connection,
            transaction,
            jobId,
            "completed",
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);
    }

    // Used by API endpoints; unowned jobs do not match an owner.
    public async Task<DocumentJobDetails?> GetJobForOwnerAsync(
        Guid jobId,
        EntraUser owner,
        CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);

        await using var command = new NpgsqlCommand(
            """
        SELECT job_id, original_filename, blob_name, status,
               chunk_count, search_backend
        FROM document_index_jobs
        WHERE job_id = @jobId
          AND owner_tenant_id = @tenantId
          AND owner_object_id = @objectId;
        """,
            connection);

        command.Parameters.AddWithValue("jobId", jobId);
        command.Parameters.AddWithValue("tenantId", owner.TenantId);
        command.Parameters.AddWithValue("objectId", owner.ObjectId);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        if (!await reader.ReadAsync(cancellationToken))
            return null;

        return new DocumentJobDetails(
            reader.GetGuid(0),
            reader.GetString(1),
            reader.GetString(2),
            reader.GetString(3),
            reader.IsDBNull(4) ? null : reader.GetInt32(4),
            reader.GetString(5));
    }

    // Load the persisted job details; PostgreSQL is the source of truth
    // for the filename, blob location, and current lifecycle state.
    public async Task<DocumentJobDetails?> GetJobAsync(
        Guid jobId,
        CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);

        await using var command = new NpgsqlCommand(
            """
        SELECT job_id, original_filename, blob_name, status, chunk_count,search_backend
        FROM document_index_jobs
        WHERE job_id = @jobId;
        """,
            connection);

        command.Parameters.AddWithValue("jobId", jobId);

        await using var reader =
            await command.ExecuteReaderAsync(cancellationToken);

        if (!await reader.ReadAsync(cancellationToken))
            return null;

         return new DocumentJobDetails(
         reader.GetGuid(0),
         reader.GetString(1),
         reader.GetString(2),
         reader.GetString(3),
         reader.IsDBNull(4) ? null : reader.GetInt32(4),
         reader.GetString(5));

    }

    // Read lifecycle events in the order they were recorded.
    public async Task<IReadOnlyList<DocumentJobEvent>> GetHistoryAsync(
        Guid jobId,
        EntraUser owner,
        CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);

        await using var command = new NpgsqlCommand(
            """
        SELECT e.event_id, e.event_type, e.details, e.occurred_at
        FROM document_index_job_events e
        JOIN document_index_jobs j ON j.job_id = e.job_id
        WHERE e.job_id = @jobId
          AND j.owner_tenant_id = @tenantId
          AND j.owner_object_id = @objectId
        ORDER BY e.event_id;
        """,
            connection);

        command.Parameters.AddWithValue("jobId", jobId);
        command.Parameters.AddWithValue("tenantId", owner.TenantId);
        command.Parameters.AddWithValue("objectId", owner.ObjectId);

        await using var reader =
            await command.ExecuteReaderAsync(cancellationToken);

        var events = new List<DocumentJobEvent>();

        while (await reader.ReadAsync(cancellationToken))
        {
            events.Add(new DocumentJobEvent(
                reader.GetInt64(0),
                reader.GetString(1),
                reader.IsDBNull(2) ? null : reader.GetString(2),
                reader.GetDateTime(3)));
        }

        return events;
    }

    // Record the duplicate without changing the completed job's timestamps,
    // chunk count, or processing-attempt count.
    public async Task RecordDuplicateSkippedAsync(
        Guid jobId,
        CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);

        await using var command = new NpgsqlCommand(
            """
        INSERT INTO document_index_job_events (job_id, event_type, details)
        VALUES (
            @jobId,
            'duplicate_skipped',
            'Completed job received again; indexing was skipped.'
        );
        """,
            connection);

        command.Parameters.AddWithValue("jobId", jobId);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    // Reserves a request key and content hash before uploading the PDF.
    // A short PostgreSQL advisory lock serializes reservation decisions.
    public async Task<UploadReservation> ReserveUploadAsync(
        Guid requestKey,
        string contentHash,
        string originalFilename,
        string searchBackend,
         EntraUser owner,
        CancellationToken cancellationToken)
    {
        if (searchBackend is not ("Postgres" or "AzureAiSearch"))
        {
            throw new ArgumentException(
                "Unsupported PDF search backend.",
                nameof(searchBackend));
        }
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);

        await using var transaction =
            await connection.BeginTransactionAsync(cancellationToken);

        // All callers of this method take the same transaction-scoped lock.
        // Unique constraints remain the final protection against duplicates.
        await using (var lockCommand = new NpgsqlCommand(
            "SELECT pg_advisory_xact_lock(418311, 1);",
            connection,
            transaction))
        {
            await lockCommand.ExecuteNonQueryAsync(cancellationToken);
        }

        Guid? jobId = null;
        string? existingHash = null;
        string? existingBackend = null;
        Guid? existingTenantId = null;
        Guid? existingObjectId = null;

        // First check whether this exact request key was used before.
        await using (var command = new NpgsqlCommand(
            """
        SELECT j.job_id, j.content_hash, j.search_backend,
               j.owner_tenant_id, j.owner_object_id
        FROM document_upload_requests r
        JOIN document_index_jobs j ON j.job_id = r.job_id
        WHERE r.request_key = @requestKey;
        """,
            connection,
            transaction))
        {
            command.Parameters.AddWithValue("requestKey", requestKey);

            await using var reader =
                await command.ExecuteReaderAsync(cancellationToken);

            if (await reader.ReadAsync(cancellationToken))
            {
                jobId = reader.GetGuid(0);
                existingHash = reader.GetString(1);
                existingBackend = reader.GetString(2);
                existingTenantId = reader.IsDBNull(3) ? null : reader.GetGuid(3);
                existingObjectId = reader.IsDBNull(4) ? null : reader.GetGuid(4);
            }
        }

        if (jobId is not null)
        {
            // A request key must never return a job belonging to another user.
            // Older unowned requests are also rejected.
            if (existingTenantId != owner.TenantId ||
                existingObjectId != owner.ObjectId)
            {
                throw new InvalidOperationException(
                    "This request key cannot be used for this upload.");
            }
            if (!string.Equals(
                existingHash, contentHash, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    "This request key was already used for different content.");
            }

            // A request key identifies one upload to one backend.
            // Do not silently redirect an earlier request after a switch.
            if (!string.Equals(
                existingBackend, searchBackend, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    "This request key was already used for a different search backend.");
            }

            await transaction.CommitAsync(cancellationToken);
            return new UploadReservation(jobId.Value, IsNew: false);
        }

        // A different request may already have reserved identical PDF bytes.
        await using (var command = new NpgsqlCommand(
            """
        SELECT job_id
        FROM document_index_jobs
        WHERE content_hash = @contentHash
        AND search_backend = @searchBackend
        AND owner_tenant_id = @tenantId
        AND owner_object_id = @objectId;
        """,
            connection,
            transaction))
        {
            command.Parameters.AddWithValue("contentHash", contentHash);

            command.Parameters.AddWithValue("searchBackend", searchBackend);
            command.Parameters.AddWithValue("tenantId", owner.TenantId);
            command.Parameters.AddWithValue("objectId", owner.ObjectId);

            var result = await command.ExecuteScalarAsync(cancellationToken);

            if (result is Guid existingJobId)
                jobId = existingJobId;
        }

        var isNew = jobId is null;

        if (isNew)
        {
            jobId = Guid.NewGuid();
            var blobName = $"{jobId.Value:N}.pdf";

            // Create the job once; the endpoint uploads only for a new job.
            await using var command = new NpgsqlCommand(
                """
            INSERT INTO document_index_jobs
                (job_id, original_filename, blob_name, status, content_hash,
                 search_backend, owner_tenant_id, owner_object_id)
            VALUES
                (@jobId, @filename, @blobName, 'uploading', @contentHash,
                 @searchBackend, @tenantId, @objectId);
            """,
                connection,
                transaction);

            command.Parameters.AddWithValue("jobId", jobId.Value);
            command.Parameters.AddWithValue("filename", originalFilename);
            command.Parameters.AddWithValue("blobName", blobName);
            command.Parameters.AddWithValue("contentHash", contentHash);
            command.Parameters.AddWithValue("searchBackend", searchBackend);
            command.Parameters.AddWithValue("tenantId", owner.TenantId);
            command.Parameters.AddWithValue("objectId", owner.ObjectId);

            await command.ExecuteNonQueryAsync(cancellationToken);

            await AddEventAsync(
                connection,
                transaction,
                jobId.Value,
                "uploading",
                cancellationToken);
        }

        // Remember this request key even when it points to an existing job.
        await using (var command = new NpgsqlCommand(
            """
        INSERT INTO document_upload_requests (request_key, job_id)
        VALUES (@requestKey, @jobId);
        """,
            connection,
            transaction))
        {
            command.Parameters.AddWithValue("requestKey", requestKey);
            command.Parameters.AddWithValue("jobId", jobId!.Value);
            command.Parameters.AddWithValue("tenantId", owner.TenantId);
            command.Parameters.AddWithValue("objectId", owner.ObjectId);

            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return new UploadReservation(jobId!.Value, isNew);
    }

    public async Task<IReadOnlyList<Guid>> GetCompletedAzureAttemptsAsync(
        SearchOwner owner,
        CancellationToken cancellationToken)
    {
        // This bounded approach is suitable for the learning prototype.
        const int maximumAttempts = 500;

        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);

        await using var command = new NpgsqlCommand(
            """
        SELECT completed_attempt_id
        FROM document_index_jobs
        WHERE search_backend = 'AzureAiSearch'
          AND status = 'completed'
          AND completed_attempt_id IS NOT NULL
          AND owner_tenant_id = @tenantId
          AND owner_object_id = @objectId
        LIMIT 501;
        """,
            connection);
        command.Parameters.AddWithValue("tenantId", owner.TenantId);
        command.Parameters.AddWithValue("objectId", owner.ObjectId);

        var attempts = new List<Guid>();

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        while (await reader.ReadAsync(cancellationToken))
            attempts.Add(reader.GetGuid(0));

        if (attempts.Count > maximumAttempts)
        {
            throw new InvalidOperationException(
                "Azure search exceeds the prototype limit of 500 completed jobs.");
        }

        return attempts;
    }
}