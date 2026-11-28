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

    public DocumentIndexWorker(
        ServiceBusClient serviceBus,
        BlobContainerClient container,
        PdfSemanticIndex index,
        DocumentQueueOptions options,
        ILogger<DocumentIndexWorker> logger)
    {
        _serviceBus = serviceBus;
        _container = container;
        _index = index;
        _options = options;
        _logger = logger;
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

    private async Task ProcessMessageAsync(
        ProcessMessageEventArgs args)
    {
        var jobText = args.Message.Body.ToString();

        if (!Guid.TryParseExact(jobText, "N", out var jobId))
        {
            await args.DeadLetterMessageAsync(
                args.Message,
                "InvalidJobId",
                "The message does not contain a valid job ID.",
                args.CancellationToken);

            return;
        }

        var blob = _container.GetBlobClient($"{jobId:N}.pdf");
        var directory = Path.Combine(
            Path.GetTempPath(), "ArchitectureCopilot", Guid.NewGuid().ToString("N"));
        var filePath = Path.Combine(directory, $"{jobId:N}.pdf");

        try
        {
            var properties = await blob.GetPropertiesAsync(
                cancellationToken: args.CancellationToken);

            if (properties.Value.Metadata.TryGetValue("state", out var state)
                && state == "completed")
            {
                await args.CompleteMessageAsync(
                    args.Message, args.CancellationToken);
                return;
            }

            await blob.SetMetadataAsync(
                new Dictionary<string, string> { ["state"] = "processing" },
                cancellationToken: args.CancellationToken);

            Directory.CreateDirectory(directory);

            await blob.DownloadToAsync(filePath, args.CancellationToken);

            if (!args.Message.ApplicationProperties.TryGetValue(
                "originalFileName", out var value) ||
            value is not string originalFileName ||
            string.IsNullOrWhiteSpace(originalFileName))
            {
                throw new InvalidDataException(
                    "The document job is missing its original filename.");
            }

            var count = await _index.IndexAsync(
                filePath,
                args.CancellationToken,
                originalFileName: originalFileName);

            await blob.SetMetadataAsync(
                new Dictionary<string, string>
                {
                    ["state"] = "completed",
                    ["chunks"] = count.ToString(
                        System.Globalization.CultureInfo.InvariantCulture)
                },
                cancellationToken: args.CancellationToken);

            await args.CompleteMessageAsync(
                args.Message, args.CancellationToken);
        }
        catch (OperationCanceledException)
            when (args.CancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Document job {JobId} failed.", jobId);

            // If recording the failure fails, allow the message to be retried.
            await blob.SetMetadataAsync(
                new Dictionary<string, string> { ["state"] = "failed" },
                cancellationToken: args.CancellationToken);

            await args.DeadLetterMessageAsync(
                args.Message,
                "IndexingFailed",
                "See the worker logs for details.",
                args.CancellationToken);
        }
        finally
        {
            if (File.Exists(filePath))
                File.Delete(filePath);

            if (Directory.Exists(directory))
                Directory.Delete(directory);
        }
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