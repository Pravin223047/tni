using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using TNI.Application.Abstractions.Email;
using TNI.Application.Abstractions.Persistence;
using TNI.Application.Abstractions.Reports;
using TNI.Domain.Entities;
using TNI.Domain.Enums;
using TNI.Infrastructure.Configuration;
using TNI.Infrastructure.Persistence.Context;
using Microsoft.EntityFrameworkCore;

namespace TNI.Infrastructure.Reports;

public sealed class ReportDispatchWorker(
    IServiceScopeFactory scopeFactory,
    IOptions<ReportDispatchOptions> options,
    ILogger<ReportDispatchWorker> logger,
    IConfiguration? configuration = null) : BackgroundService
{
    private readonly ReportDispatchOptions _options = options.Value;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Effective configuration only: presence flags, never secret values.
        var smtpHostConfigured = !string.IsNullOrWhiteSpace(configuration?["EmailSettings:SmtpServer"]);
        var senderConfigured = !string.IsNullOrWhiteSpace(configuration?["EmailSettings:SenderEmail"]);
        var passwordConfigured = !string.IsNullOrWhiteSpace(configuration?["EmailSettings:Password"]);
        var hrEmailConfigured = !string.IsNullOrWhiteSpace(configuration?["ReportEmail:HrEmail"]);
        if (!_options.Enabled)
        {
            logger.LogWarning(
                "Claim report/mail dispatch worker is DISABLED, so queued mail will not be sent. " +
                "Check ReportDispatch:Enabled in Azure App Configuration (it overrides appsettings.json), set it to true and restart the API. " +
                "Enabled={Enabled} PollIntervalSeconds={PollIntervalSeconds} MaxAttempts={MaxAttempts} " +
                "SmtpHostConfigured={SmtpHostConfigured} SenderConfigured={SenderConfigured} PasswordConfigured={PasswordConfigured} HrEmailConfigured={HrEmailConfigured}",
                _options.Enabled, _options.PollIntervalSeconds, _options.MaxAttempts,
                smtpHostConfigured, senderConfigured, passwordConfigured, hrEmailConfigured);
            await LogQueueSummaryAsync("disabled", stoppingToken);
            return;
        }

        logger.LogInformation(
            "Claim report/mail dispatch worker started. Enabled={Enabled} PollIntervalSeconds={PollIntervalSeconds} " +
            "MaxAttempts={MaxAttempts} ProcessingLeaseMinutes={ProcessingLeaseMinutes} " +
            "SmtpHostConfigured={SmtpHostConfigured} SenderConfigured={SenderConfigured} PasswordConfigured={PasswordConfigured} HrEmailConfigured={HrEmailConfigured}",
            _options.Enabled, _options.PollIntervalSeconds, _options.MaxAttempts, _options.ProcessingLeaseMinutes,
            smtpHostConfigured, senderConfigured, passwordConfigured, hrEmailConfigured);
        if (!smtpHostConfigured || !senderConfigured || !passwordConfigured)
            logger.LogWarning(
                "Claim mail SMTP configuration is incomplete; dispatch will fail until it is fixed. " +
                "SmtpHostConfigured={SmtpHostConfigured} SenderConfigured={SenderConfigured} PasswordConfigured={PasswordConfigured}",
                smtpHostConfigured, senderConfigured, passwordConfigured);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                // No idle heartbeat log: an empty queue is normal and the
                // per-minute summary only flooded the terminal. Queue state
                // is still logged at startup when disabled, on every job,
                // and in the employee/HR Mail debug panel.
                var processed = await ProcessOneAsync(stoppingToken);
                if (!processed)
                    await Task.Delay(TimeSpan.FromSeconds(Math.Max(1, _options.PollIntervalSeconds)), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                logger.LogError(ex,
                    "Claim report/mail dispatch worker iteration failed; it will retry after the poll interval. PollIntervalSeconds={PollIntervalSeconds}",
                    _options.PollIntervalSeconds);
                await Task.Delay(TimeSpan.FromSeconds(Math.Max(1, _options.PollIntervalSeconds)), stoppingToken);
            }
        }
        logger.LogInformation("Claim report/mail dispatch worker stopped.");
    }

    private async Task LogQueueSummaryAsync(string state, CancellationToken ct)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<TNIIntelligenceDbContext>();
            var now = DateTime.UtcNow;
            var pending = await db.TniReportDispatchJobs.CountAsync(x => x.Status == TniReportDispatchStatus.Pending, ct);
            var failed = await db.TniReportDispatchJobs.CountAsync(x => x.Status == TniReportDispatchStatus.Failed, ct);
            var processing = await db.TniReportDispatchJobs.CountAsync(x => x.Status == TniReportDispatchStatus.Processing, ct);
            var due = await db.TniReportDispatchJobs.CountAsync(x =>
                (x.Status == TniReportDispatchStatus.Pending || x.Status == TniReportDispatchStatus.Failed) &&
                x.NextAttemptAtUtc <= now, ct);
            var oldest = await db.TniReportDispatchJobs.AsNoTracking()
                .Where(x => x.Status == TniReportDispatchStatus.Pending || x.Status == TniReportDispatchStatus.Failed)
                .OrderBy(x => x.CreatedAtUtc)
                .Select(x => new { x.Id, x.ApplicationId, x.AssessmentId, x.Status, x.AttemptCount, x.NextAttemptAtUtc, x.LastErrorCode, x.UpdatedAtUtc })
                .FirstOrDefaultAsync(ct);
            logger.LogDebug(
                "Claim report/mail dispatch queue summary. State={State} Enabled={Enabled} Pending={Pending} Failed={Failed} Processing={Processing} DueNow={DueNow} " +
                "OldestJobId={OldestJobId} OldestApplicationId={OldestApplicationId} OldestAssessmentId={OldestAssessmentId} OldestStatus={OldestStatus} " +
                "OldestAttempt={OldestAttempt} OldestNextAttemptAtUtc={OldestNextAttemptAtUtc} OldestLastErrorCode={OldestLastErrorCode} OldestUpdatedAtUtc={OldestUpdatedAtUtc}",
                state, _options.Enabled, pending, failed, processing, due,
                oldest?.Id, oldest?.ApplicationId, oldest?.AssessmentId, oldest?.Status.ToString(),
                oldest?.AttemptCount, oldest?.NextAttemptAtUtc, oldest?.LastErrorCode, oldest?.UpdatedAtUtc);
            if (!_options.Enabled && pending + failed > 0)
                logger.LogWarning(
                    "Claim mail is queued but the dispatch worker is disabled. Pending={Pending} Failed={Failed} DueNow={DueNow}. " +
                    "Set ReportDispatch:Enabled=true (Azure App Configuration overrides appsettings.json) and restart the API; HR Resend/employee Refresh only requeues, it cannot send while disabled.",
                    pending, failed, due);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (Exception ex)
        {
            logger.LogError(ex, "Could not read claim report/mail dispatch queue summary. State={State}", state);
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
        logger.LogInformation(
            "Claim report/mail dispatch job claimed. DispatchJobId={DispatchJobId} ApplicationId={ApplicationId} AssessmentId={AssessmentId} Attempt={Attempt}/{MaxAttempts} ProgressPercent={ProgressPercent}",
            job.Id, job.ApplicationId, job.AssessmentId, job.AttemptCount, _options.MaxAttempts, 92);

        try
        {
            var dbCheck = scope.ServiceProvider.GetRequiredService<TNIIntelligenceDbContext>();
            var latestAssessmentId = await dbCheck.TniApplicationAssessments.AsNoTracking()
                .Where(x => x.ApplicationId == job.ApplicationId)
                .OrderByDescending(x => x.AssessedAt).ThenByDescending(x => x.Id)
                .Select(x => (Guid?)x.Id).FirstOrDefaultAsync(ct);
            var claimStatus = await dbCheck.TniApplications.AsNoTracking()
                .Where(x => x.Id == job.ApplicationId).Select(x => x.Status).FirstOrDefaultAsync(ct);
            if (latestAssessmentId != job.AssessmentId || claimStatus is TniApplicationStatus.Approved or TniApplicationStatus.Rejected or TniApplicationStatus.Draft)
            {
                await jobs.MarkCompletedAsync(job.Id, ct);
                logger.LogInformation("Superseded or closed claim report/mail dispatch skipped. DispatchJobId={DispatchJobId} ApplicationId={ApplicationId} AssessmentId={AssessmentId} LatestAssessmentId={LatestAssessmentId} ClaimStatus={ClaimStatus}",
                    job.Id, job.ApplicationId, job.AssessmentId, latestAssessmentId, claimStatus);
                return true;
            }
            var processingJobs = scope.ServiceProvider.GetRequiredService<ITniApplicationProcessingJobRepository>();
            await processingJobs.UpdateProgressByApplicationAsync(job.ApplicationId, 92, "GeneratingReports",
                "Assessment complete. PDF reports are being generated in the background.", ct);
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

            logger.LogInformation(
                "Claim report generation check. DispatchJobId={DispatchJobId} ApplicationId={ApplicationId} AssessmentId={AssessmentId} " +
                "EmployeeGenerationCompleted={EmployeeGenerationCompleted} HrGenerationCompleted={HrGenerationCompleted} ReportCount={ReportCount} ReportTypes={ReportTypes} ProgressPercent={ProgressPercent}",
                job.Id, job.ApplicationId, job.AssessmentId, employee, hr, reports.Count,
                string.Join(",", reports.Select(x => x.ReportType.ToString())), 95);
            if (!ReportCompletionGate.IsReady(employee, hr, reports.Select(x => x.ReportType).ToArray()))
                throw new InvalidOperationException("ReportCompletionGateNotSatisfied");

            await processingJobs.UpdateProgressByApplicationAsync(job.ApplicationId, 95, "SendingMail",
                "PDF reports are ready. Employee and HR mail is being sent in the background.", ct);
            await AddTimelineEventOnceAsync(db, job.ApplicationId, "ReportGenerated",
                $"AssessmentKey={job.AssessmentId}; Assessment reports generated.", ct);
            var email = scope.ServiceProvider.GetRequiredService<IReportEmailDeliveryService>();
            await email.SendReportsAsync(job.AssessmentId, ct);
            await processingJobs.UpdateProgressByApplicationAsync(job.ApplicationId, 98, "ConfirmingMail",
                "Mail sending finished. Confirming employee and HR delivery status.", ct);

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
            logger.LogInformation(
                "Claim mail delivery check. DispatchJobId={DispatchJobId} ApplicationId={ApplicationId} AssessmentId={AssessmentId} " +
                "EmployeeSent={EmployeeSent} HrSent={HrSent} DeliveryCount={DeliveryCount} DeliveryStatuses={DeliveryStatuses} ProgressPercent={ProgressPercent}",
                job.Id, job.ApplicationId, job.AssessmentId, employeeSent, hrSent, deliveries.Count,
                string.Join(",", deliveries.Select(x => $"{x.ReportType}:{x.Status}")), 98);
            if (!employeeSent || !hrSent || !allSent)
                throw new InvalidOperationException("ReportEmailCompletionGateNotSatisfied");

            await jobs.MarkCompletedAsync(job.Id, ct);
            await processingJobs.UpdateProgressByApplicationAsync(job.ApplicationId, 100, "Complete",
                "Processing complete. Mail Sent.", ct);
            await AddTimelineEventOnceAsync(db, job.ApplicationId, "MailSent",
                $"AssessmentKey={job.AssessmentId}; Employee and HR report mail sent.", ct);
            logger.LogInformation(
                "Claim report/mail dispatch completed. DispatchJobId={DispatchJobId} ApplicationId={ApplicationId} AssessmentId={AssessmentId} Attempts={AttemptCount} ProgressPercent={ProgressPercent} MailStatus={MailStatus}",
                job.Id, job.ApplicationId, job.AssessmentId, job.AttemptCount, 100, "Mail Sent");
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
                ex.Message.Contains("ReportEmailCompletionGateNotSatisfied", StringComparison.Ordinal) ? "ReportEmailCompletionGateNotSatisfied" :
                ex.Message.Contains("AttachmentStorageFailed", StringComparison.Ordinal) ? "AttachmentStorageFailed" :
                ex.Message.Contains("ReportAttachmentInvalid", StringComparison.Ordinal) ? "AttachmentInvalid" :
                ex.Message.Contains("ReportAttachmentIntegrityFailed", StringComparison.Ordinal) ? "AttachmentIntegrityFailed" :
                ex.Message.Contains("SmtpTimeout", StringComparison.Ordinal) ? "SmtpTimeout" :
                ex.Message.Contains("SmtpOrDeliveryFailed", StringComparison.Ordinal) ? "SmtpOrDeliveryFailed" :
                "ReportDispatchFailed";
            await SafeFailAsync(jobs, job.Id, code, job.AttemptCount, ct);
            try
            {
                var processingJobs = scope.ServiceProvider.GetRequiredService<ITniApplicationProcessingJobRepository>();
                await processingJobs.UpdateProgressByApplicationAsync(job.ApplicationId, 92, "ReportAndMailRetry",
                    "Report or mail delivery needs another attempt. It will retry automatically in the background; HR can also resend email.", CancellationToken.None);
            }
            catch (Exception progressEx) { logger.LogWarning(progressEx, "Could not persist report/mail retry progress. ApplicationId={ApplicationId}", job.ApplicationId); }
            logger.LogError(ex,
                "Claim report/mail dispatch failed and was persisted for retry/HR resend. DispatchJobId={DispatchJobId} ApplicationId={ApplicationId} AssessmentId={AssessmentId} ErrorCode={ErrorCode} Attempt={Attempt}/{MaxAttempts}",
                job.Id, job.ApplicationId, job.AssessmentId, code, job.AttemptCount, _options.MaxAttempts);
        }
        return true;
    }

    private static async Task AddTimelineEventOnceAsync(
        TNIIntelligenceDbContext db, Guid applicationId, string eventType, string remarks, CancellationToken ct)
    {
        var eventKey = remarks.Split(';', 2)[0];
        if (await db.TniApplicationWorkflowEvents.AsNoTracking()
            .AnyAsync(x => x.ApplicationId == applicationId && x.EventType == eventType &&
                x.Remarks != null && x.Remarks.StartsWith(eventKey), ct)) return;
        var status = await db.TniApplications.AsNoTracking()
            .Where(x => x.Id == applicationId).Select(x => x.Status.ToString()).SingleOrDefaultAsync(ct) ?? "UnderReview";
        db.TniApplicationWorkflowEvents.Add(TniApplicationWorkflowEvent.CreateSystemProcessingEvent(
            applicationId, eventType, status, status, Guid.NewGuid().ToString("N"), remarks));
        await db.SaveChangesAsync(ct);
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
            logger.LogWarning(
                "Claim report/mail dispatch retry scheduled. DispatchJobId={DispatchJobId} ErrorCode={ErrorCode} Attempt={Attempt}/{MaxAttempts} RetryDelaySeconds={RetryDelaySeconds} Terminal={Terminal}",
                id, code, attempt, _options.MaxAttempts, delaySeconds, attempt >= _options.MaxAttempts);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Could not persist report dispatch failure. DispatchJobId={DispatchJobId}", id);
        }
    }
}
