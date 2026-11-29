using Architecture.Core.Rag;
using Azure.Messaging.ServiceBus;
using Azure.Storage.Blobs;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

public sealed record DocumentQueueOptions(string QueueName);

public sealed class DocumentIndexWorker : BackgroundService
{
    private readonly ServiceBusClient _serviceBus;
    private readonly BlobContainerClient _container;
    private readonly PdfSemanticIndex _index;
    private readonly DocumentQueueOptions _options;
    private readonly ILogger<DocumentIndexWorker> _logger;
    private readonly DocumentJobStore _jobs;

    public DocumentIndexWorker(
        ServiceBusClient serviceBus,
        BlobContainerClient container,
        PdfSemanticIndex index,
        DocumentQueueOptions options,
        ILogger<DocumentIndexWorker> logger,
        DocumentJobStore jobs)
    {
        _serviceBus = serviceBus;
        _container = container;
        _index = index;
        _options = options;
        _logger = logger;
        _jobs = jobs;
    }

    protected override async Task ExecuteAsync(
        CancellationToken stoppingToken)
    {
        await using var processor = _serviceBus.CreateProcessor(
            _options.QueueName,
            new ServiceBusProcessorOptions
            {
                AutoCompleteMessages = false,
                MaxConcurrentCalls = 1,
                MaxAutoLockRenewalDuration = TimeSpan.FromHours(1)
            });

        processor.ProcessMessageAsync += ProcessMessageAsync;
        processor.ProcessErrorAsync += ProcessErrorAsync;

        await processor.StartProcessingAsync(stoppingToken);

        try
        {
            await Task.Delay(Timeout.Infinite, stoppingToken);
        }
        catch (OperationCanceledException)
            when (stoppingToken.IsCancellationRequested)
        {
        }
        finally
        {
            await processor.StopProcessingAsync(CancellationToken.None);
        }
    }

    private async Task ProcessMessageAsync(ProcessMessageEventArgs args)
    {
        var cancellationToken = args.CancellationToken;

        if (!Guid.TryParseExact(
            args.Message.Body.ToString(), "N", out var jobId))
        {
            await args.DeadLetterMessageAsync(
                args.Message,
                "InvalidJobId",
                "The message does not contain a valid job ID.",
                cancellationToken);

            return;
        }

        var job = await _jobs.GetJobAsync(jobId, cancellationToken);

        if (job is null)
        {
            await args.DeadLetterMessageAsync(
                args.Message,
                "UnknownJob",
                "No PostgreSQL job exists for this message.",
                cancellationToken);

            return;
        }

        if (job.Status == "completed")
        {
            // Persist evidence that this delivery was skipped before acknowledging it.
            await _jobs.RecordDuplicateSkippedAsync(jobId, cancellationToken);

            _logger.LogInformation(
                "Skipped duplicate delivery for completed job {JobId}.",
                jobId);

            await args.CompleteMessageAsync(args.Message, cancellationToken);
            return;
        }

        if (job.Status == "failed")
        {
            await args.DeadLetterMessageAsync(
                args.Message,
                "JobFailed",
                "The job is already marked failed.",
                cancellationToken);

            return;
        }

        // Only one worker can obtain a live claim for this job.
        var claimToken = await _jobs.TryClaimAsync(
            jobId, TimeSpan.FromHours(1), cancellationToken);

        if (claimToken is null)
        {
            // Do not acknowledge a job just because another worker owns it.
            throw new InvalidOperationException(
                $"Job {jobId} could not be claimed.");
        }

        var directory = Path.Combine(
            Path.GetTempPath(),
            "ArchitectureCopilot",
            Guid.NewGuid().ToString("N"));

        // Keep the job ID as the indexed document identity.
        var filePath = Path.Combine(directory, $"{jobId:N}.pdf");

        try
        {
            Directory.CreateDirectory(directory);

            var blob = _container.GetBlobClient(job.BlobName);
            await blob.DownloadToAsync(filePath, cancellationToken);

            // IndexAsync saves chunks and marks the job completed in one
            // PostgreSQL transaction, provided this claim is still valid.
            await _index.IndexAsync(
                filePath,
                cancellationToken,
                originalFileName: job.OriginalFilename,
                jobId: jobId,
                claimToken: claimToken.Value);
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Document job {JobId} failed.", jobId);

            // Do not mark the job failed if the claim is no longer ours.
            var markedFailed = await _jobs.FailClaimAsync(
                jobId,
                claimToken.Value,
                "Indexing failed; see server logs.",
                cancellationToken);

            if (!markedFailed)
                throw;

            await args.DeadLetterMessageAsync(
                args.Message,
                "IndexingFailed",
                "See server logs for details.",
                cancellationToken);

            return;
        }
        finally
        {
            if (File.Exists(filePath))
                File.Delete(filePath);

            if (Directory.Exists(directory))
                Directory.Delete(directory);
        }

        // Acknowledge only after PostgreSQL has committed the indexed job.
        await args.CompleteMessageAsync(args.Message, cancellationToken);
    }
    private Task ProcessErrorAsync(ProcessErrorEventArgs args)
    {
        _logger.LogError(
            args.Exception,
            "Service Bus error from {ErrorSource}.",
            args.ErrorSource);

        return Task.CompletedTask;
    }
}