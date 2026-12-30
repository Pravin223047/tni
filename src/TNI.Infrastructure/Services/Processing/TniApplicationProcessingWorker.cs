using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TNI.Application.Abstractions.Persistence;
using TNI.Application.Abstractions.Processing;
using TNI.Domain.Entities;

namespace TNI.Infrastructure.Services.Processing;

/// <summary>Durable job runner skeleton. Lease renewal always uses a separate DI scope/DbContext.</summary>
public sealed class TniApplicationProcessingWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<TniApplicationProcessingWorker> _logger;
    private readonly TimeSpan _leaseDuration;
    private readonly TimeSpan _heartbeatInterval;
    private readonly TimeSpan _retryDelay;
    private readonly TimeSpan _pollInterval;

    public TniApplicationProcessingWorker(IServiceScopeFactory scopeFactory, ILogger<TniApplicationProcessingWorker> logger)
        : this(scopeFactory, logger, TimeSpan.FromMinutes(2), TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(1), TimeSpan.FromSeconds(5)) { }

    public TniApplicationProcessingWorker(IServiceScopeFactory scopeFactory, ILogger<TniApplicationProcessingWorker> logger,
        TimeSpan leaseDuration, TimeSpan heartbeatInterval, TimeSpan retryDelay, TimeSpan pollInterval)
    {
        if (leaseDuration <= TimeSpan.Zero || heartbeatInterval <= TimeSpan.Zero || heartbeatInterval >= leaseDuration)
            throw new ArgumentOutOfRangeException(nameof(heartbeatInterval), "Heartbeat must be positive and shorter than the lease.");
        _scopeFactory = scopeFactory; _logger = logger; _leaseDuration = leaseDuration;
        _heartbeatInterval = heartbeatInterval; _retryDelay = retryDelay; _pollInterval = pollInterval;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var processed = await ProcessNextJobOnceAsync(stoppingToken);
                if (!processed) await Task.Delay(_pollInterval, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Application processing worker iteration failed.");
                await Task.Delay(_pollInterval, stoppingToken);
            }
        }
    }

    /// <summary>Processes at most one job; public to support deterministic host-level tests.</summary>
    public async Task<bool> ProcessNextJobOnceAsync(CancellationToken cancellationToken = default)
    {
        TniApplicationProcessingJob? job;
        using (var claimScope = _scopeFactory.CreateScope())
        {
            var jobs = claimScope.ServiceProvider.GetRequiredService<ITniApplicationProcessingJobRepository>();
            job = await jobs.TryClaimNextAsync(_leaseDuration, cancellationToken);
        }
        if (job is null) return false;
        if (job.LeaseToken is null) throw new InvalidOperationException("Claimed processing job has no lease token.");

        var correlationId = Guid.NewGuid().ToString("N");
        _logger.LogInformation(
            "Application processing job claimed. JobId={JobId} ApplicationId={ApplicationId} Attempt={Attempt}/{MaxAttempts} CorrelationId={CorrelationId}",
            job.Id, job.ApplicationId, job.AttemptCount, job.MaxAttempts, correlationId);
        using var workScope = _scopeFactory.CreateScope();
        var repository = workScope.ServiceProvider.GetRequiredService<ITniApplicationProcessingJobRepository>();
        var events = workScope.ServiceProvider.GetRequiredService<ITniApplicationWorkflowEventWriter>();
        var processor = workScope.ServiceProvider.GetRequiredService<IApplicationProcessingJobProcessor>();
        using var leaseLost = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var leaseOwned = 1;
        var heartbeat = RenewLeaseLoopAsync(job.Id, job.LeaseToken.Value, () =>
        {
            Interlocked.Exchange(ref leaseOwned, 0);
            leaseLost.Cancel();
        }, leaseLost.Token);

        try
        {
            await events.AddAsync(TniApplicationWorkflowEvent.CreateSystemProcessingEvent(job.ApplicationId,
                "ProcessingStarted", "Submitted", "Submitted", correlationId,
                "Claim processing started in the background."), cancellationToken);
            var outcome = await processor.ProcessAsync(job.ApplicationId, job.Id, job.LeaseToken.Value, correlationId, leaseLost.Token);
            if (Volatile.Read(ref leaseOwned) == 0) return true;

            if (outcome == ProcessingJobOutcome.Failed)
                throw new InvalidOperationException("Processor returned a failed outcome.");

            if (!await repository.MarkCompletedAsync(job.Id, job.LeaseToken.Value, cancellationToken))
            {
                Interlocked.Exchange(ref leaseOwned, 0);
                _logger.LogWarning("Job {JobId} lost its lease before completion; completion was prevented.", job.Id);
                return true;
            }
            return true;
        }
        catch (OperationCanceledException) when (leaseLost.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning("Job {JobId} lost its lease; it will not be completed by this worker.", job.Id);
            return true;
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogError(ex,
                "Application processing job failed. JobId={JobId} ApplicationId={ApplicationId} ExceptionType={ExceptionType} CorrelationId={CorrelationId}",
                job.Id, job.ApplicationId, ex.GetType().FullName, correlationId);
            if (Volatile.Read(ref leaseOwned) == 1)
            {
                try
                {
                    await events.AddAsync(TniApplicationWorkflowEvent.CreateSystemProcessingEvent(job.ApplicationId,
                        "ProcessingFailed", "Submitted", "Submitted", correlationId,
                        "Claim processing needs another attempt and will retry automatically."), cancellationToken);
                    var failed = await repository.MarkFailedAsync(job.Id, job.LeaseToken.Value,
                        "ProcessingFailed", _retryDelay, cancellationToken);
                    if (!failed) _logger.LogWarning("Could not mark job {JobId} failed because its lease is no longer owned.", job.Id);
                }
                catch (Exception persistenceException)
                {
                    _logger.LogError(persistenceException, "Could not persist failure for job {JobId}.", job.Id);
                }
            }
            return true;
        }
        finally
        {
            leaseLost.Cancel();
            try { await heartbeat; } catch (OperationCanceledException) { }
        }
    }

    private async Task RenewLeaseLoopAsync(Guid jobId, Guid leaseToken, Action onLeaseLost, CancellationToken cancellationToken)
    {
        while (true)
        {
            await Task.Delay(_heartbeatInterval, cancellationToken);
            using var heartbeatScope = _scopeFactory.CreateScope();
            var jobs = heartbeatScope.ServiceProvider.GetRequiredService<ITniApplicationProcessingJobRepository>();
            if (!await jobs.RenewLeaseAsync(jobId, leaseToken, _leaseDuration, cancellationToken))
            {
                onLeaseLost();
                return;
            }
        }
    }
}
