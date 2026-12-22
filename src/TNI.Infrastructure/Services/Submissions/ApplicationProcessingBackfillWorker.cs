using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TNI.Application.Abstractions.Persistence;
using TNI.Application.Abstractions.Processing;

namespace TNI.Infrastructure.Services.Submissions;

/// <summary>Recovers complete submitted claims that have no pending, processing or retry-scheduled job.</summary>
public sealed class ApplicationProcessingBackfillWorker : BackgroundService
{
    private const int BatchSize = 50;
    private static readonly TimeSpan PollInterval = TimeSpan.FromMinutes(2);
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<ApplicationProcessingBackfillWorker> _logger;

    public ApplicationProcessingBackfillWorker(IServiceScopeFactory scopeFactory, ILogger<ApplicationProcessingBackfillWorker> logger)
    { _scopeFactory = scopeFactory; _logger = logger; }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await ScanAsync(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception exception) { _logger.LogError(exception, "Application processing backfill scan failed."); }
            try { await Task.Delay(PollInterval, stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
        }
    }

    public async Task ScanAsync(CancellationToken cancellationToken)
    {
        DateTime? cursorCreatedAt = null;
        Guid? cursorId = null;
        var recovered = 0;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var scope = _scopeFactory.CreateScope();
            var applications = scope.ServiceProvider.GetRequiredService<ITniApplicationRepository>();
            var jobs = scope.ServiceProvider.GetRequiredService<ITniApplicationProcessingJobRepository>();
            var batch = await applications.GetApplicationsNeedingProcessingAsync(cursorCreatedAt, cursorId, BatchSize, cancellationToken);
            if (batch.Count == 0) break;
            foreach (var application in batch)
            {
                await jobs.EnqueueAsync(application.Id, ApplicationProcessingJobKeys.ForRecovery(application), ct: cancellationToken);
                recovered++;
            }
            var last = batch[^1];
            cursorCreatedAt = last.CreatedAt;
            cursorId = last.Id;
            if (batch.Count < BatchSize) break;
        }
        if (recovered > 0) _logger.LogInformation("Recovered {Count} submitted applications into the processing queue.", recovered);
    }
}
