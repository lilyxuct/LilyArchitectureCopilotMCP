using Azure.Messaging.ServiceBus;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;

public sealed class DocumentOutboxDispatcher : BackgroundService
{
    private readonly string _connectionString;
    private readonly ServiceBusSender _sender;
    private readonly ILogger<DocumentOutboxDispatcher> _logger;

    public DocumentOutboxDispatcher(
        string connectionString,
        ServiceBusSender sender,
        ILogger<DocumentOutboxDispatcher> logger)
    {
        _connectionString = connectionString;
        _sender = sender;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var published = await PublishOneAsync(stoppingToken);

                // Wait when there is no work; otherwise continue draining.
                if (!published)
                    await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
            catch (OperationCanceledException)
                when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (OperationCanceledException)
            {
                _logger.LogWarning("Outbox publication timed out; retrying.");
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
            catch (ServiceBusException ex)
            {
                _logger.LogError(ex, "Service Bus publication failed; retrying.");
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
            catch (NpgsqlException ex)
            {
                _logger.LogError(ex, "Outbox database operation failed; retrying.");
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }
    }

    // Lock one pending row so another dispatcher cannot publish it at the
    // same time. A crash releases the lock and leaves the row pending.
    private async Task<bool> PublishOneAsync(CancellationToken stoppingToken)
    {
        using var timeout =
            CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        var cancellationToken = timeout.Token;

        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var transaction =
            await connection.BeginTransactionAsync(cancellationToken);

        Guid jobId;

        await using (var command = new NpgsqlCommand(
            """
            SELECT o.job_id
            FROM document_index_outbox o
            JOIN document_index_jobs j ON j.job_id = o.job_id
            WHERE o.published_at IS NULL
              AND o.next_attempt_at <= now()
              AND j.status = 'queued'
            ORDER BY o.created_at
            FOR UPDATE OF o SKIP LOCKED
            LIMIT 1;
            """,
            connection,
            transaction))
        {
            var result = await command.ExecuteScalarAsync(cancellationToken);

            if (result is null)
                return false;

            jobId = (Guid)result;
        }

        // Sending and the database commit cannot be atomic. If the process
        // stops between them, the same job ID may be sent again.
        var message = new ServiceBusMessage(jobId.ToString("N"))
        {
            MessageId = jobId.ToString("N")
        };

        await _sender.SendMessageAsync(message, cancellationToken);

        await using (var command = new NpgsqlCommand(
            """
            UPDATE document_index_outbox
            SET published_at = now(),
                attempt_count = attempt_count + 1,
                last_error = NULL
            WHERE job_id = @jobId;
            """,
            connection,
            transaction))
        {
            command.Parameters.AddWithValue("jobId", jobId);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        await using (var command = new NpgsqlCommand(
            """
            INSERT INTO document_index_job_events (job_id, event_type)
            VALUES (@jobId, 'published');
            """,
            connection,
            transaction))
        {
            command.Parameters.AddWithValue("jobId", jobId);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return true;
    }
}