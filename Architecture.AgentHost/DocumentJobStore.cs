using Npgsql;

public sealed class DocumentJobStore
{
    private readonly string _connectionString;

    public sealed record DocumentJobDetails(
    Guid JobId,
    string OriginalFilename,
    string BlobName,
    string Status,
    int? ChunkCount);

    public sealed record DocumentJobEvent(
    long EventId,
    string EventType,
    string? Details,
    DateTime OccurredAt);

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
        SELECT job_id, original_filename, blob_name, status, chunk_count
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
         reader.IsDBNull(4) ? null : reader.GetInt32(4));
    }

    // Read lifecycle events in the order they were recorded.
    public async Task<IReadOnlyList<DocumentJobEvent>> GetHistoryAsync(
        Guid jobId,
        CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);

        await using var command = new NpgsqlCommand(
            """
        SELECT event_id, event_type, details, occurred_at
        FROM document_index_job_events
        WHERE job_id = @jobId
        ORDER BY event_id;
        """,
            connection);

        command.Parameters.AddWithValue("jobId", jobId);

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
}