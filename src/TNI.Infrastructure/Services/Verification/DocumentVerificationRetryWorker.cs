using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TNI.Application.Abstractions.Persistence;
using TNI.Application.Abstractions.Verification;
using TNI.Domain.Entities;
using TNI.Domain.Enums;

namespace TNI.Infrastructure.Services.Verification;
/// <summary>
/// Automatically retries failed document verification operations
/// when their scheduled retry time has elapsed.
/// </summary>
public sealed class DocumentVerificationRetryWorker : BackgroundService
{
    private const int BatchSize = 10;
    private const int MaxProcessingAttempts = 3;
    private const int RetryDelayMinutes = 5;
    private static readonly TimeSpan PollingInterval =
        TimeSpan.FromMinutes(1);
    private const int StaleProcessingTimeoutMinutes = 15;
    private static readonly TimeSpan HeartbeatInterval = TimeSpan.FromMinutes(5);
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<DocumentVerificationRetryWorker> _logger;
    public DocumentVerificationRetryWorker(
        IServiceScopeFactory scopeFactory,
        ILogger<DocumentVerificationRetryWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }
    protected override async Task ExecuteAsync(
        CancellationToken stoppingToken)
    {
        _logger.LogInformation(
            "Document verification retry worker started.");
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ProcessRetryBatchAsync(stoppingToken);
            }
            catch (OperationCanceledException)
                when (stoppingToken.IsCancellationRequested)
            {
                break;
            }

            catch (Exception exception)
            {
                _logger.LogError(
                    exception,
                    "An error occurred while processing the document retry batch.");
            }
            try
            {
                await Task.Delay(
                    PollingInterval,
                    stoppingToken);
            }
            catch (OperationCanceledException)
                when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
        _logger.LogInformation(
            "Document verification retry worker stopped.");
    }

    private async Task ProcessRetryBatchAsync(
        CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var documentRepository = scope.ServiceProvider
            .GetRequiredService<ITniApplicationDocumentRepository>();
        var verificationService = scope.ServiceProvider
            .GetRequiredService<IDocumentVerificationService>();
        var unitOfWork = scope.ServiceProvider
            .GetRequiredService<IUnitOfWork>();
        await RecoverStaleDocumentsAsync(
            documentRepository,
            cancellationToken);
        var eligibleDocuments =
            await documentRepository.GetDocumentsEligibleForRetryAsync(
                DateTime.UtcNow,
                BatchSize,
                cancellationToken);
        if (eligibleDocuments.Count == 0)
        {
            return;
        }
        _logger.LogInformation(
            "Found {DocumentCount} documents eligible for retry.",
            eligibleDocuments.Count);
        foreach (var candidate in eligibleDocuments)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                // Step 1: Atomically claim the document.
                var claimed = await documentRepository.TryClaimDocumentForRetryAsync(
                    candidate.Id,
                    DateTime.UtcNow,
                    MaxProcessingAttempts,
                    cancellationToken);
                if (!claimed)
                {
                    _logger.LogInformation(
                        "Document {DocumentId} was already claimed or is no longer eligible.",
                        candidate.Id);
                    continue;
                }

                // Step 2: Retrieve the claimed document as a tracked entity.
                var document = await documentRepository.GetByIdAsync(
                    candidate.Id,
                    cancellationToken);

                if (document is null)
                {
                    _logger.LogError(
                        "Document {DocumentId} was claimed but could not be retrieved.",
                        candidate.Id);
                    continue;
                }
                try
                {
                    // Step 3: Execute document verification.
                    var result = await VerifyWithHeartbeatAsync(
                        document,
                        verificationService,
                        cancellationToken);

                    // Step 4: Apply the verification result.
                    switch (result.Status)
                    {
                        case DocumentVerificationStatus.Verified:
                            document.MarkVerified(result.Notes);
                            break;
                        case DocumentVerificationStatus.Rejected:
                            document.MarkRejected(
                                result.Notes ?? "Document verification failed.");
                            break;
                        case DocumentVerificationStatus.RequiresReview:
                            document.MarkRequiresReview(
                                result.Notes ?? "Manual review is required.");
                            break;
                        default:
                            throw new InvalidOperationException(
                                $"Unsupported verification result: {result.Status}.");
                    }

                    await unitOfWork.SaveChangesAsync(cancellationToken);

                    _logger.LogInformation(
                        "Document {DocumentId} retry completed with status {Status}.",
                        document.Id,
                        document.VerificationStatus);
                }
                catch (OperationCanceledException)
                    when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception exception)
                {
                    var retryAt = DateTime.UtcNow.AddMinutes(
                        RetryDelayMinutes);

                    document.MarkProcessingFailed(
                        "A technical error occurred during document verification.",
                        retryAt,
                        MaxProcessingAttempts);

                    await unitOfWork.SaveChangesAsync(cancellationToken);
                    _logger.LogWarning(
                        exception,
                        "Document {DocumentId} verification retry failed. Attempt {AttemptCount} of {MaxAttempts}.",
                        document.Id,
                        document.ProcessingAttemptCount,
                        MaxProcessingAttempts);
                }
            }
            catch (OperationCanceledException)
                when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                _logger.LogError(
                    exception,
                    "Could not process retry candidate {DocumentId}.",
                    candidate.Id);
            }
        }
    }

    private async Task RecoverStaleDocumentsAsync(
        ITniApplicationDocumentRepository documentRepository,
        CancellationToken cancellationToken)
    {
        var cutoffTime = DateTime.UtcNow.AddMinutes(
            -StaleProcessingTimeoutMinutes);
        var staleDocuments =
            await documentRepository.GetStaleProcessingDocumentsAsync(
                cutoffTime,
                BatchSize,
                cancellationToken);
        if (staleDocuments.Count == 0)
        {
            return;
        }
        _logger.LogWarning(
            "Found {DocumentCount} documents with expired processing heartbeats.",
            staleDocuments.Count);
        foreach (var candidate in staleDocuments)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var utcNow = DateTime.UtcNow;
                var recovered =
                    await documentRepository.TryRecoverStaleProcessingDocumentAsync(
                        candidate.Id,
                        cutoffTime,
                        utcNow,
                        utcNow.AddMinutes(RetryDelayMinutes),
                        MaxProcessingAttempts,
                        cancellationToken);
                if (!recovered)
                {
                    _logger.LogInformation(
                        "Document {DocumentId} was not recovered because its processing state or heartbeat changed.",
                        candidate.Id);
                    continue;
                }
                _logger.LogWarning(
                    "Recovered stale document {DocumentId}.",
                    candidate.Id);
            }
            catch (OperationCanceledException)
                when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                _logger.LogError(
                    exception,
                    "Failed to recover stale document {DocumentId}.",
                    candidate.Id);
            }
        }
    }
    private async Task<DocumentVerificationResult> VerifyWithHeartbeatAsync(
    TniApplicationDocument document,
    IDocumentVerificationService verificationService,
    CancellationToken cancellationToken)
    {
        using var verificationCts =
            CancellationTokenSource.CreateLinkedTokenSource(
                cancellationToken);

        var verificationTask = verificationService.VerifyAsync(
            document,
            verificationCts.Token);

        while (!verificationTask.IsCompleted)
        {
            using var delayCts =
                CancellationTokenSource.CreateLinkedTokenSource(
                    cancellationToken);

            var delayTask = Task.Delay(
                HeartbeatInterval,
                delayCts.Token);

            var completedTask = await Task.WhenAny(
                verificationTask,
                delayTask);

            if (completedTask == verificationTask)
            {
                delayCts.Cancel();
                break;
            }

            cancellationToken.ThrowIfCancellationRequested();

            using var heartbeatScope = _scopeFactory.CreateScope();

            var repository = heartbeatScope.ServiceProvider
                .GetRequiredService<ITniApplicationDocumentRepository>();

            var refreshed = await repository.TryRefreshProcessingHeartbeatAsync(
                document.Id,
                DateTime.UtcNow,
                cancellationToken);
            if (!refreshed)
            {
                await verificationCts.CancelAsync();
                _logger.LogWarning(
                    "Heartbeat renewal failed for document {DocumentId}. Its processing lease may have been lost.",
                    document.Id);
                throw new InvalidOperationException(
                    $"Processing lease was lost for document {document.Id}.");
            }
        }
        return await verificationTask;
    }

}
