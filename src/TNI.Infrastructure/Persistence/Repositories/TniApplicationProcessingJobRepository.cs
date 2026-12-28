using Microsoft.EntityFrameworkCore;
using TNI.Application.Abstractions.Persistence;
using TNI.Domain.Entities;
using TNI.Infrastructure.Persistence.Context;

namespace TNI.Infrastructure.Persistence.Repositories;

/// <summary>SQL Server-safe claim uses a conditional UPDATE as the single-winner gate.</summary>
public sealed class TniApplicationProcessingJobRepository(TNIIntelligenceDbContext db) : ITniApplicationProcessingJobRepository
{
    public async Task<TniApplicationProcessingJob> EnqueueAsync(Guid applicationId, string idempotencyKey, int maxAttempts = 5, CancellationToken ct = default)
    {
        var existing = await db.TniApplicationProcessingJobs.AsNoTracking().SingleOrDefaultAsync(x => x.IdempotencyKey == idempotencyKey, ct);
        if (existing is not null)
        {
            if (existing.Status is TniProcessingJobStatus.Failed or TniProcessingJobStatus.Completed)
            {
                var now = DateTime.UtcNow;
                await db.TniApplicationProcessingJobs.Where(x => x.Id == existing.Id && x.IdempotencyKey == idempotencyKey)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, TniProcessingJobStatus.Pending)
                        .SetProperty(x => x.AttemptCount, 0).SetProperty(x => x.NextAttemptAtUtc, now)
                        .SetProperty(x => x.LeaseToken, (Guid?)null).SetProperty(x => x.LeaseExpiresAtUtc, (DateTime?)null)
                        .SetProperty(x => x.CompletedAtUtc, (DateTime?)null).SetProperty(x => x.LastErrorCode, (string?)null)
                        .SetProperty(x => x.UpdatedAtUtc, now), ct);
                return await db.TniApplicationProcessingJobs.AsNoTracking().SingleAsync(x => x.Id == existing.Id, ct);
            }
            return existing;
        }
        var job = TniApplicationProcessingJob.Create(applicationId, idempotencyKey, maxAttempts);
        db.TniApplicationProcessingJobs.Add(job);
        try { await db.SaveChangesAsync(ct); return job; }
        catch (DbUpdateException)
        {
            db.Entry(job).State = EntityState.Detached;
            var winner = await db.TniApplicationProcessingJobs.AsNoTracking().SingleOrDefaultAsync(x => x.IdempotencyKey == idempotencyKey, ct);
            if (winner is not null) return winner;
            throw;
        }
    }

    public async Task<TniApplicationProcessingJob?> TryClaimNextAsync(TimeSpan leaseDuration, CancellationToken ct = default)
    {
        if (leaseDuration <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(leaseDuration));
        var now = DateTime.UtcNow;
        // A worker that died on its final attempt must not leave an expired Processing row stuck forever.
        await db.TniApplicationProcessingJobs
            .Where(x => x.Status == TniProcessingJobStatus.Processing && x.LeaseExpiresAtUtc <= now && x.AttemptCount >= x.MaxAttempts)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, TniProcessingJobStatus.Failed)
                .SetProperty(x => x.LastErrorCode, "LeaseExpiredMaxAttempts")
                .SetProperty(x => x.LeaseToken, (Guid?)null).SetProperty(x => x.LeaseExpiresAtUtc, (DateTime?)null)
                .SetProperty(x => x.UpdatedAtUtc, now), ct);
        var id = await db.TniApplicationProcessingJobs.AsNoTracking()
            .Where(x => x.AttemptCount < x.MaxAttempts &&
                ((x.Status == TniProcessingJobStatus.Pending || x.Status == TniProcessingJobStatus.RetryScheduled) && x.NextAttemptAtUtc <= now ||
                 x.Status == TniProcessingJobStatus.Processing && x.LeaseExpiresAtUtc <= now))
            .OrderBy(x => x.NextAttemptAtUtc).ThenBy(x => x.CreatedAtUtc).Select(x => (Guid?)x.Id).FirstOrDefaultAsync(ct);
        if (id is null) return null;
        var token = Guid.NewGuid(); var expiry = now.Add(leaseDuration);
        var changed = await db.TniApplicationProcessingJobs.Where(x => x.Id == id && x.AttemptCount < x.MaxAttempts &&
            ((x.Status == TniProcessingJobStatus.Pending || x.Status == TniProcessingJobStatus.RetryScheduled) && x.NextAttemptAtUtc <= now ||
             x.Status == TniProcessingJobStatus.Processing && x.LeaseExpiresAtUtc <= now))
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, TniProcessingJobStatus.Processing)
                .SetProperty(x => x.AttemptCount, x => x.AttemptCount + 1).SetProperty(x => x.LeaseToken, (Guid?)token)
                .SetProperty(x => x.LeaseExpiresAtUtc, expiry).SetProperty(x => x.UpdatedAtUtc, now), ct);
        if (changed != 1) return null;
        return await db.TniApplicationProcessingJobs.AsNoTracking().SingleAsync(x => x.Id == id, ct);
    }

    public async Task<bool> RenewLeaseAsync(Guid jobId, Guid leaseToken, TimeSpan leaseDuration, CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        return await db.TniApplicationProcessingJobs.Where(x => x.Id == jobId && x.Status == TniProcessingJobStatus.Processing && x.LeaseToken == leaseToken && x.LeaseExpiresAtUtc > now)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.LeaseExpiresAtUtc, now.Add(leaseDuration)).SetProperty(x => x.UpdatedAtUtc, now), ct) == 1;
    }

    public async Task<bool> MarkCompletedAsync(Guid jobId, Guid leaseToken, CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        return await db.TniApplicationProcessingJobs.Where(x => x.Id == jobId && x.Status == TniProcessingJobStatus.Processing && x.LeaseToken == leaseToken)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, TniProcessingJobStatus.Completed).SetProperty(x => x.CompletedAtUtc, now)
                .SetProperty(x => x.LeaseToken, (Guid?)null).SetProperty(x => x.LeaseExpiresAtUtc, (DateTime?)null).SetProperty(x => x.UpdatedAtUtc, now), ct) == 1;
    }

    public async Task<bool> MarkFailedAsync(Guid jobId, Guid leaseToken, string errorCode, TimeSpan retryDelay, CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        var safeCode = string.IsNullOrWhiteSpace(errorCode) ? "ProcessingFailed" : errorCode[..Math.Min(errorCode.Length, 80)];
        var job = await db.TniApplicationProcessingJobs.AsNoTracking().SingleOrDefaultAsync(x => x.Id == jobId && x.Status == TniProcessingJobStatus.Processing && x.LeaseToken == leaseToken, ct);
        if (job is null) return false;
        var terminal = job.AttemptCount >= job.MaxAttempts;
        return await db.TniApplicationProcessingJobs.Where(x => x.Id == jobId && x.Status == TniProcessingJobStatus.Processing && x.LeaseToken == leaseToken)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, terminal ? TniProcessingJobStatus.Failed : TniProcessingJobStatus.RetryScheduled)
                .SetProperty(x => x.LastErrorCode, safeCode).SetProperty(x => x.NextAttemptAtUtc, terminal ? DateTime.MaxValue : now.Add(retryDelay))
                .SetProperty(x => x.LeaseToken, (Guid?)null).SetProperty(x => x.LeaseExpiresAtUtc, (DateTime?)null).SetProperty(x => x.UpdatedAtUtc, now), ct) == 1;
    }
}
