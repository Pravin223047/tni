using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TNI.Application.Abstractions.Email;
using TNI.Application.Abstractions.Persistence;
using TNI.Application.Abstractions.Reports;
using TNI.Domain.Enums;
using TNI.Infrastructure.Configuration;
using TNI.Infrastructure.Persistence.Context;
using Microsoft.EntityFrameworkCore;

namespace TNI.Infrastructure.Reports;

public sealed class ReportDispatchWorker(
    IServiceScopeFactory scopeFactory,
    IOptions<ReportDispatchOptions> options,
    ILogger<ReportDispatchWorker> logger) : BackgroundService
{
    private readonly ReportDispatchOptions _options = options.Value;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.Enabled)
        {
            logger.LogInformation("Report dispatch worker is disabled.");
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var processed = await ProcessOneAsync(stoppingToken);
                if (!processed)
                    await Task.Delay(TimeSpan.FromSeconds(Math.Max(1, _options.PollIntervalSeconds)), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                logger.LogError(ex, "Report dispatch worker iteration failed.");
                await Task.Delay(TimeSpan.FromSeconds(Math.Max(1, _options.PollIntervalSeconds)), stoppingToken);
            }
        }
    }

    internal async Task<bool> ProcessOneAsync(CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var jobs = scope.ServiceProvider.GetRequiredService<ITniReportDispatchJobRepository>();
        var job = await jobs.TryClaimNextAsync(
            Math.Max(1, _options.MaxAttempts),
            TimeSpan.FromMinutes(Math.Max(1, _options.ProcessingLeaseMinutes)), ct);
        if (job is null) return false;

        try
        {
            var orchestrator = scope.ServiceProvider.GetRequiredService<IApplicationReportOrchestrator>();
            await orchestrator.GenerateAllAsync(job.AssessmentId, ct);

            // The email service is called only after both generation lifecycle rows and
            // both persisted artifact metadata rows prove completion.
            var db = scope.ServiceProvider.GetRequiredService<TNIIntelligenceDbContext>();
            var reports = await db.TniApplicationReports.AsNoTracking()
                .Where(x => x.AssessmentId == job.AssessmentId)
                .Select(x => new { x.Id, x.ReportType }).ToListAsync(ct);
            var employee = await db.TniReportGenerations.AsNoTracking()
                .AnyAsync(x => x.AssessmentId == job.AssessmentId &&
                    x.ReportType == TniReportType.Employee && x.Status == TniReportGenerationStatus.Completed, ct);
            var hr = await db.TniReportGenerations.AsNoTracking()
                .AnyAsync(x => x.AssessmentId == job.AssessmentId &&
                    x.ReportType == TniReportType.HR && x.Status == TniReportGenerationStatus.Completed, ct);

            if (!ReportCompletionGate.IsReady(employee, hr, reports.Select(x => x.ReportType).ToArray()))
                throw new InvalidOperationException("ReportCompletionGateNotSatisfied");

            var email = scope.ServiceProvider.GetRequiredService<IReportEmailDeliveryService>();
            await email.SendReportsAsync(job.AssessmentId, ct);

            var reportIds = reports.Select(x => x.Id).ToArray();
            var deliveries = await db.TniReportEmailDeliveries.AsNoTracking()
                .Where(x => reportIds.Contains(x.ReportId))
                .Select(x => new { x.ReportId, x.ReportType, x.Status })
                .ToListAsync(ct);
            var employeeSent = deliveries.Any(x => x.ReportType == TniReportType.Employee &&
                x.Status == TniReportEmailDeliveryStatus.Sent);
            var hrSent = deliveries.Any(x => x.ReportType == TniReportType.HR &&
                x.Status == TniReportEmailDeliveryStatus.Sent);
            var allSent = deliveries.Count > 0 &&
                deliveries.All(x => x.Status == TniReportEmailDeliveryStatus.Sent);
            if (!employeeSent || !hrSent || !allSent)
                throw new InvalidOperationException("ReportEmailCompletionGateNotSatisfied");

            await jobs.MarkCompletedAsync(job.Id, ct);
            logger.LogInformation("Assessment report dispatch completed. AssessmentId={AssessmentId} Attempts={AttemptCount}",
                job.AssessmentId, job.AttemptCount);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            await SafeFailAsync(jobs, job.Id, "WorkerCancelled", job.AttemptCount, CancellationToken.None);
            throw;
        }
        catch (Exception ex)
        {
            var code = ex.Message.Contains("HrRecipientUnavailable", StringComparison.Ordinal) ? "HrRecipientUnavailable" :
                ex.Message.Contains("SmtpAuthenticationFailed", StringComparison.Ordinal) ? "SmtpAuthenticationFailed" :
                ex.Message.Contains("SmtpConfigurationMissing", StringComparison.Ordinal) ? "SmtpConfigurationMissing" :
                ex.Message.Contains("RecipientUnavailable", StringComparison.Ordinal) ? "RecipientUnavailable" :
                ex.Message.Contains("RecipientRejected", StringComparison.Ordinal) ? "RecipientRejected" :
                ex.Message.Contains("SmtpTransientFailure", StringComparison.Ordinal) ? "SmtpTransientFailure" :
                ex.Message == "ReportCompletionGateNotSatisfied" ? "ReportCompletionGateNotSatisfied" :
                "ReportDispatchFailed";
            await SafeFailAsync(jobs, job.Id, code, job.AttemptCount, ct);
            logger.LogError(ex, "Assessment report dispatch failed. AssessmentId={AssessmentId} ErrorCode={ErrorCode} Attempt={Attempt}",
                job.AssessmentId, code, job.AttemptCount);
        }
        return true;
    }

    private async Task SafeFailAsync(ITniReportDispatchJobRepository jobs, Guid id, string code, int attempt, CancellationToken ct)
    {
        try
        {
            var delaySeconds = Math.Min(
                Math.Max(1, _options.MaxRetryDelaySeconds),
                Math.Max(1, _options.InitialRetryDelaySeconds) * Math.Pow(2, Math.Max(0, attempt - 1)));
            await jobs.MarkFailedAsync(id, code, TimeSpan.FromSeconds(delaySeconds),
                Math.Max(1, _options.MaxAttempts), ct);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Could not persist report dispatch failure. DispatchJobId={DispatchJobId}", id);
        }
    }
}
