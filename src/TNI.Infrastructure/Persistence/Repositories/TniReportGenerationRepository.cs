using Microsoft.EntityFrameworkCore;
using TNI.Application.Abstractions.Persistence;
using TNI.Domain.Entities;
using TNI.Domain.Enums;
using TNI.Infrastructure.Persistence.Context;

namespace TNI.Infrastructure.Persistence.Repositories;

public sealed class TniReportGenerationRepository(
    TNIIntelligenceDbContext db) : ITniReportGenerationRepository
{
    private static readonly TimeSpan ProcessingLease = TimeSpan.FromMinutes(30);

    public async Task<TniReportGeneration> GetOrCreateAsync(
        Guid applicationId,
        Guid assessmentId,
        TniReportType reportType,
        CancellationToken ct = default)
    {
        var row = await db.TniReportGenerations.SingleOrDefaultAsync(
            x => x.AssessmentId == assessmentId && x.ReportType == reportType, ct);
        if (row is not null) return row;

        var created = TniReportGeneration.Create(applicationId, assessmentId, reportType);
        db.TniReportGenerations.Add(created);
        try
        {
            await db.SaveChangesAsync(ct);
            return created;
        }
        catch (DbUpdateException)
        {
            db.Entry(created).State = EntityState.Detached;
            var winner = await db.TniReportGenerations.SingleOrDefaultAsync(
                x => x.AssessmentId == assessmentId && x.ReportType == reportType, ct);
            if (winner is not null) return winner;
            throw;
        }
    }

    // A single conditional UPDATE is the claim. Pending/Failed rows are claimable;
    // Processing rows are reclaimable only after the 30-minute lease expires.
    public async Task<bool> TryClaimAsync(Guid id, CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        var staleBefore = now.Subtract(ProcessingLease);

        var changed = await db.TniReportGenerations
            .Where(x => x.Id == id &&
                (x.Status == TniReportGenerationStatus.Pending ||
                 x.Status == TniReportGenerationStatus.Failed ||
                 (x.Status == TniReportGenerationStatus.Processing &&
                  x.UpdatedAtUtc <= staleBefore)))
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(x => x.Status, TniReportGenerationStatus.Processing)
                .SetProperty(x => x.AttemptCount, x => x.AttemptCount + 1)
                .SetProperty(x => x.UpdatedAtUtc, now)
                .SetProperty(x => x.LastErrorCode, (string?)null), ct);

        return changed == 1;
    }

    public async Task MarkCompletedAsync(Guid id, CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        var changed = await db.TniReportGenerations
            .Where(x => x.Id == id && x.Status == TniReportGenerationStatus.Processing)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(x => x.Status, TniReportGenerationStatus.Completed)
                .SetProperty(x => x.CompletedAtUtc, now)
                .SetProperty(x => x.UpdatedAtUtc, now)
                .SetProperty(x => x.LastErrorCode, (string?)null), ct);

        if (changed != 1)
            throw new InvalidOperationException("Report generation is not in Processing state.");
    }

    public async Task MarkFailedAsync(Guid id, string errorCode, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(errorCode))
            throw new ArgumentException("Error code is required.", nameof(errorCode));

        var code = errorCode[..Math.Min(errorCode.Length, 80)];
        var now = DateTime.UtcNow;

        await db.TniReportGenerations
            .Where(x => x.Id == id && x.Status == TniReportGenerationStatus.Processing)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(x => x.Status, TniReportGenerationStatus.Failed)
                .SetProperty(x => x.LastErrorCode, code)
                .SetProperty(x => x.UpdatedAtUtc, now), ct);
    }

    public async Task<IReadOnlyList<TniReportGeneration>> GetByAssessmentIdAsync(
        Guid assessmentId, CancellationToken ct = default) =>
        await db.TniReportGenerations.AsNoTracking()
            .Where(x => x.AssessmentId == assessmentId)
            .ToListAsync(ct);

    public Task<TniReportGeneration?> GetAsync(
        Guid assessmentId,
        TniReportType reportType,
        CancellationToken ct = default) =>
        db.TniReportGenerations.AsNoTracking().SingleOrDefaultAsync(
            x => x.AssessmentId == assessmentId && x.ReportType == reportType, ct);
}
