using Microsoft.EntityFrameworkCore;
using TNI.Application.Abstractions.Persistence;
using TNI.Domain.Entities;
using TNI.Domain.Enums;
using TNI.Infrastructure.Persistence.Context;

namespace TNI.Infrastructure.Persistence.Repositories;

public sealed class TniReportDispatchJobRepository(TNIIntelligenceDbContext db) : ITniReportDispatchJobRepository
{
    public async Task<TniReportDispatchJob> EnqueueAsync(Guid assessmentId, Guid applicationId, CancellationToken ct = default)
    {
        var current = await db.TniReportDispatchJobs.AsNoTracking()
            .SingleOrDefaultAsync(x => x.AssessmentId == assessmentId, ct);
        if (current is not null)
        {
            if (current.Status != TniReportDispatchStatus.Processing)
                await db.TniReportDispatchJobs.Where(x => x.Id == current.Id)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(x => x.Status, TniReportDispatchStatus.Pending)
                        .SetProperty(x => x.AttemptCount, 0)
                        .SetProperty(x => x.NextAttemptAtUtc, DateTime.UtcNow)
                        .SetProperty(x => x.UpdatedAtUtc, DateTime.UtcNow), ct);
            return current;
        }

        var created = TniReportDispatchJob.Create(assessmentId, applicationId);
        db.TniReportDispatchJobs.Add(created);
        try
        {
            await db.SaveChangesAsync(ct);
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
        // Auto-requeue terminally failed (queued-but-not-sent) jobs after 30 minutes
        // so a transient SMTP/config outage cannot strand email forever.
        await db.TniReportDispatchJobs
            .Where(x => x.Status == TniReportDispatchStatus.Failed &&
                x.NextAttemptAtUtc == DateTime.MaxValue && x.UpdatedAtUtc <= now.AddMinutes(-5))
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.Status, TniReportDispatchStatus.Pending)
                .SetProperty(x => x.AttemptCount, 0)
                .SetProperty(x => x.NextAttemptAtUtc, now)
                .SetProperty(x => x.UpdatedAtUtc, now), ct);
        var candidateId = await db.TniReportDispatchJobs.AsNoTracking()
            .Where(x => x.AttemptCount < maxAttempts &&
                ((x.Status == TniReportDispatchStatus.Pending || x.Status == TniReportDispatchStatus.Failed) &&
                    x.NextAttemptAtUtc <= now ||
                 x.Status == TniReportDispatchStatus.Processing && x.UpdatedAtUtc <= staleBefore))
            .OrderBy(x => x.NextAttemptAtUtc)
            .ThenBy(x => x.CreatedAtUtc)
            .Select(x => (Guid?)x.Id)
            .FirstOrDefaultAsync(ct);

        if (candidateId is null) return null;

        var affected = await db.TniReportDispatchJobs
            .Where(x => x.Id == candidateId &&
                x.AttemptCount < maxAttempts &&
                (((x.Status == TniReportDispatchStatus.Pending || x.Status == TniReportDispatchStatus.Failed) && x.NextAttemptAtUtc <= now) ||
                 (x.Status == TniReportDispatchStatus.Processing && x.UpdatedAtUtc <= staleBefore)))
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.Status, TniReportDispatchStatus.Processing)
                .SetProperty(x => x.AttemptCount, x => x.AttemptCount + 1)
                .SetProperty(x => x.UpdatedAtUtc, now)
                .SetProperty(x => x.LastErrorCode, (string?)null), ct);

        if (affected != 1) return null;
        return await db.TniReportDispatchJobs.AsNoTracking().SingleAsync(x => x.Id == candidateId, ct);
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
    }

    public async Task<TniReportDispatchJob> RequeueAsync(Guid assessmentId, Guid applicationId, CancellationToken ct = default)
    {
        var current = await db.TniReportDispatchJobs.AsNoTracking()
            .SingleOrDefaultAsync(x => x.AssessmentId == assessmentId, ct);
        if (current is null) return await EnqueueAsync(assessmentId, applicationId, ct);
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
            return await db.TniReportDispatchJobs.AsNoTracking().SingleAsync(x => x.Id == current.Id, ct);
        }
        return current;
    }
}
