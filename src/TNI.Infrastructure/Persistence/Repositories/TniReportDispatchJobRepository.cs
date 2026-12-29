using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using TNI.Application.Abstractions.Persistence;
using TNI.Domain.Entities;
using TNI.Domain.Enums;
using TNI.Infrastructure.Persistence.Context;

namespace TNI.Infrastructure.Persistence.Repositories;

public sealed class TniReportDispatchJobRepository(
    TNIIntelligenceDbContext db,
    ILogger<TniReportDispatchJobRepository>? logger = null) : ITniReportDispatchJobRepository
{
    private readonly ILogger<TniReportDispatchJobRepository> _logger =
        logger ?? NullLogger<TniReportDispatchJobRepository>.Instance;
    private static readonly TimeSpan RequeueStaleLease = TimeSpan.FromMinutes(15);

    public async Task<TniReportDispatchJob> EnqueueAsync(Guid assessmentId, Guid applicationId, CancellationToken ct = default)
    {
        var current = await db.TniReportDispatchJobs.AsNoTracking()
            .SingleOrDefaultAsync(x => x.AssessmentId == assessmentId, ct);
        if (current is not null)
        {
            if (current.Status != TniReportDispatchStatus.Processing)
            {
                var now = DateTime.UtcNow;
                await db.TniReportDispatchJobs.Where(x => x.Id == current.Id)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(x => x.Status, TniReportDispatchStatus.Pending)
                        .SetProperty(x => x.AttemptCount, 0)
                        .SetProperty(x => x.NextAttemptAtUtc, now)
                        .SetProperty(x => x.CompletedAtUtc, (DateTime?)null)
                        .SetProperty(x => x.LastErrorCode, (string?)null)
                        .SetProperty(x => x.UpdatedAtUtc, now), ct);
                _logger.LogInformation(
                    "Claim report/mail dispatch requeued by enqueue. DispatchJobId={DispatchJobId} ApplicationId={ApplicationId} AssessmentId={AssessmentId} PreviousStatus={PreviousStatus}",
                    current.Id, applicationId, assessmentId, current.Status);
            }
            else
            {
                _logger.LogInformation(
                    "Claim report/mail dispatch already processing; enqueue did not duplicate it. DispatchJobId={DispatchJobId} ApplicationId={ApplicationId} AssessmentId={AssessmentId} Attempt={Attempt}",
                    current.Id, applicationId, assessmentId, current.AttemptCount);
            }
            return current;
        }

        var created = TniReportDispatchJob.Create(assessmentId, applicationId);
        db.TniReportDispatchJobs.Add(created);
        try
        {
            await db.SaveChangesAsync(ct);
            _logger.LogInformation(
                "Claim report/mail dispatch queued. DispatchJobId={DispatchJobId} ApplicationId={ApplicationId} AssessmentId={AssessmentId} Status={Status} NextAttemptAtUtc={NextAttemptAtUtc}",
                created.Id, applicationId, assessmentId, created.Status, created.NextAttemptAtUtc);
            return created;
        }
        catch (DbUpdateException)
        {
            db.Entry(created).State = EntityState.Detached;
            var winner = await db.TniReportDispatchJobs.AsNoTracking()
                .SingleOrDefaultAsync(x => x.AssessmentId == assessmentId, ct);
            if (winner is not null) return winner;
            throw;
        }
    }

    public Task<TniReportDispatchJob?> GetByAssessmentIdAsync(Guid assessmentId, CancellationToken ct = default) =>
        db.TniReportDispatchJobs.AsNoTracking().SingleOrDefaultAsync(x => x.AssessmentId == assessmentId, ct);

    public async Task<TniReportDispatchJob?> TryClaimNextAsync(int maxAttempts, TimeSpan staleLease, CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        var staleBefore = now - staleLease;
        // Auto-requeue terminally failed / attempt-exhausted jobs after five
        // minutes so a transient SMTP/config outage cannot strand email forever.
        var autoRequeued = await db.TniReportDispatchJobs
            .Where(x => x.UpdatedAtUtc <= now.AddMinutes(-5) &&
                ((x.Status == TniReportDispatchStatus.Failed && x.NextAttemptAtUtc == DateTime.MaxValue) ||
                 ((x.Status == TniReportDispatchStatus.Pending || x.Status == TniReportDispatchStatus.Failed) &&
                  x.AttemptCount >= maxAttempts)))
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.Status, TniReportDispatchStatus.Pending)
                .SetProperty(x => x.AttemptCount, 0)
                .SetProperty(x => x.NextAttemptAtUtc, now)
                .SetProperty(x => x.CompletedAtUtc, (DateTime?)null)
                .SetProperty(x => x.UpdatedAtUtc, now), ct);
        if (autoRequeued > 0)
            _logger.LogWarning(
                "Claim report/mail dispatch auto-requeued exhausted jobs. Count={Count} MaxAttempts={MaxAttempts}",
                autoRequeued, maxAttempts);

        // A stale Processing lease is reclaimable even at max attempts: the
        // previous worker may have died after claiming its final attempt.
        var candidateId = await db.TniReportDispatchJobs.AsNoTracking()
            .Where(x =>
                ((x.Status == TniReportDispatchStatus.Pending || x.Status == TniReportDispatchStatus.Failed) &&
                    x.AttemptCount < maxAttempts && x.NextAttemptAtUtc <= now) ||
                 (x.Status == TniReportDispatchStatus.Processing && x.UpdatedAtUtc <= staleBefore))
            .OrderBy(x => x.NextAttemptAtUtc)
            .ThenBy(x => x.CreatedAtUtc)
            .Select(x => (Guid?)x.Id)
            .FirstOrDefaultAsync(ct);

        if (candidateId is null) return null;

        var affected = await db.TniReportDispatchJobs
            .Where(x => x.Id == candidateId &&
                (((x.Status == TniReportDispatchStatus.Pending || x.Status == TniReportDispatchStatus.Failed) &&
                    x.AttemptCount < maxAttempts && x.NextAttemptAtUtc <= now) ||
                 (x.Status == TniReportDispatchStatus.Processing && x.UpdatedAtUtc <= staleBefore)))
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.Status, TniReportDispatchStatus.Processing)
                .SetProperty(x => x.AttemptCount, x => x.AttemptCount >= maxAttempts ? 1 : x.AttemptCount + 1)
                .SetProperty(x => x.UpdatedAtUtc, now)
                .SetProperty(x => x.LastErrorCode, (string?)null), ct);

        if (affected != 1)
        {
            _logger.LogWarning(
                "Claim report/mail dispatch claim lost to another worker. DispatchJobId={DispatchJobId}",
                candidateId);
            return null;
        }
        var claimed = await db.TniReportDispatchJobs.AsNoTracking().SingleAsync(x => x.Id == candidateId, ct);
        _logger.LogInformation(
            "Claim report/mail dispatch job claimed from queue. DispatchJobId={DispatchJobId} ApplicationId={ApplicationId} AssessmentId={AssessmentId} Attempt={Attempt}/{MaxAttempts}",
            claimed.Id, claimed.ApplicationId, claimed.AssessmentId, claimed.AttemptCount, maxAttempts);
        return claimed;
    }

    public async Task MarkCompletedAsync(Guid id, CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        var affected = await db.TniReportDispatchJobs
            .Where(x => x.Id == id && x.Status == TniReportDispatchStatus.Processing)
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.Status, TniReportDispatchStatus.Completed)
                .SetProperty(x => x.CompletedAtUtc, now)
                .SetProperty(x => x.UpdatedAtUtc, now)
                .SetProperty(x => x.LastErrorCode, (string?)null), ct);
        if (affected != 1) throw new InvalidOperationException("Dispatch job is not Processing.");
        _logger.LogInformation("Claim report/mail dispatch job marked completed. DispatchJobId={DispatchJobId}", id);
    }

    public async Task MarkFailedAsync(Guid id, string errorCode, TimeSpan retryDelay, int maxAttempts, CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        var terminal = await db.TniReportDispatchJobs.AsNoTracking()
            .Where(x => x.Id == id).Select(x => x.AttemptCount >= maxAttempts).SingleAsync(ct);
        var safeCode = string.IsNullOrWhiteSpace(errorCode) ? "DispatchFailed" : errorCode[..Math.Min(errorCode.Length, 80)];
        await db.TniReportDispatchJobs
            .Where(x => x.Id == id && x.Status == TniReportDispatchStatus.Processing)
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.Status, TniReportDispatchStatus.Failed)
                .SetProperty(x => x.LastErrorCode, safeCode)
                .SetProperty(x => x.NextAttemptAtUtc, terminal ? DateTime.MaxValue : now.Add(retryDelay))
                .SetProperty(x => x.UpdatedAtUtc, now), ct);
        _logger.LogWarning(
            "Claim report/mail dispatch job marked failed. DispatchJobId={DispatchJobId} ErrorCode={ErrorCode} Terminal={Terminal} NextAttemptAtUtc={NextAttemptAtUtc}",
            id, safeCode, terminal, terminal ? DateTime.MaxValue : now.Add(retryDelay));
    }

    public async Task<TniReportDispatchJob> RequeueAsync(Guid assessmentId, Guid applicationId, CancellationToken ct = default)
    {
        var current = await db.TniReportDispatchJobs.AsNoTracking()
            .SingleOrDefaultAsync(x => x.AssessmentId == assessmentId, ct);
        if (current is null) return await EnqueueAsync(assessmentId, applicationId, ct);
        var staleProcessing = current.Status == TniReportDispatchStatus.Processing &&
            current.UpdatedAtUtc <= DateTime.UtcNow - RequeueStaleLease;
        if (current.Status != TniReportDispatchStatus.Processing || staleProcessing)
        {
            var now = DateTime.UtcNow;
            await db.TniReportDispatchJobs.Where(x => x.Id == current.Id)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(x => x.Status, TniReportDispatchStatus.Pending)
                    .SetProperty(x => x.AttemptCount, 0)
                    .SetProperty(x => x.NextAttemptAtUtc, now)
                    .SetProperty(x => x.CompletedAtUtc, (DateTime?)null)
                    .SetProperty(x => x.LastErrorCode, (string?)null)
                    .SetProperty(x => x.UpdatedAtUtc, now), ct);
            var requeued = await db.TniReportDispatchJobs.AsNoTracking().SingleAsync(x => x.Id == current.Id, ct);
            _logger.LogWarning(
                "Claim report/mail dispatch manually requeued. DispatchJobId={DispatchJobId} ApplicationId={ApplicationId} AssessmentId={AssessmentId} PreviousStatus={PreviousStatus} StaleProcessing={StaleProcessing} NextAttemptAtUtc={NextAttemptAtUtc}",
                requeued.Id, applicationId, assessmentId, current.Status, staleProcessing, requeued.NextAttemptAtUtc);
            return requeued;
        }
        _logger.LogInformation(
            "Claim report/mail dispatch manual requeue skipped because a fresh worker lease is active. DispatchJobId={DispatchJobId} ApplicationId={ApplicationId} AssessmentId={AssessmentId} Attempt={Attempt} UpdatedAtUtc={UpdatedAtUtc}",
            current.Id, applicationId, assessmentId, current.AttemptCount, current.UpdatedAtUtc);
        return current;
    }
}
