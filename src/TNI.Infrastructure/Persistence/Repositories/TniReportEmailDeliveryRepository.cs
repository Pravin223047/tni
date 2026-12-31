using Microsoft.EntityFrameworkCore;
using TNI.Application.Abstractions.Persistence;
using TNI.Domain.Entities;
using TNI.Domain.Enums;
using TNI.Infrastructure.Persistence.Context;

namespace TNI.Infrastructure.Persistence.Repositories;

public sealed class TniReportEmailDeliveryRepository(TNIIntelligenceDbContext db) : ITniReportEmailDeliveryRepository
{
    private static readonly TimeSpan Lease = TimeSpan.FromMinutes(15);

    public async Task<TniReportEmailDelivery> GetOrCreateAsync(Guid reportId, Guid? recipientUserId, string recipientEmail, TniReportType reportType, CancellationToken ct = default)
    {
        var normalizedEmail = recipientEmail.Trim().ToLowerInvariant();
        var existing = await db.TniReportEmailDeliveries.SingleOrDefaultAsync(
            x => x.ReportId == reportId && x.RecipientEmail == normalizedEmail && x.RecipientUserId == recipientUserId, ct);
        if (existing is not null) return existing;

        var row = TniReportEmailDelivery.Create(reportId, recipientUserId, normalizedEmail, reportType);
        db.TniReportEmailDeliveries.Add(row);
        try
        {
            await db.SaveChangesAsync(ct);
            return row;
        }
        catch (DbUpdateException)
        {
            db.Entry(row).State = EntityState.Detached;
            var winner = await db.TniReportEmailDeliveries.SingleOrDefaultAsync(
                x => x.ReportId == reportId && x.RecipientEmail == normalizedEmail && x.RecipientUserId == recipientUserId, ct);
            if (winner is not null) return winner;
            throw;
        }
    }

    public async Task<IReadOnlyList<TniReportEmailDelivery>> GetByReportIdAsync(Guid reportId, CancellationToken ct = default) =>
        await db.TniReportEmailDeliveries.AsNoTracking()
            .Where(x => x.ReportId == reportId)
            .OrderBy(x => x.ReportType)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<TniReportEmailDelivery>> GetByReportIdsAsync(
        IReadOnlyCollection<Guid> reportIds, CancellationToken ct = default) =>
        reportIds.Count == 0 ? [] : await db.TniReportEmailDeliveries.AsNoTracking()
            .Where(x => reportIds.Contains(x.ReportId))
            .OrderBy(x => x.ReportType)
            .ToListAsync(ct);

    public async Task<bool> TryClaimAsync(Guid id, CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        var stale = now - Lease;
        var affected = await db.TniReportEmailDeliveries
            .Where(x => x.Id == id &&
                (x.Status == TniReportEmailDeliveryStatus.Pending ||
                 x.Status == TniReportEmailDeliveryStatus.Failed ||
                 (x.Status == TniReportEmailDeliveryStatus.Processing && x.UpdatedAtUtc <= stale)))
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.Status, TniReportEmailDeliveryStatus.Processing)
                .SetProperty(x => x.AttemptCount, x => x.AttemptCount + 1)
                .SetProperty(x => x.UpdatedAtUtc, now)
                .SetProperty(x => x.LastErrorCode, (string?)null), ct);
        return affected == 1;
    }

    public async Task MarkSentAsync(Guid id, CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        var affected = await db.TniReportEmailDeliveries
            .Where(x => x.Id == id && x.Status == TniReportEmailDeliveryStatus.Processing)
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.Status, TniReportEmailDeliveryStatus.Sent)
                .SetProperty(x => x.SentAtUtc, now)
                .SetProperty(x => x.UpdatedAtUtc, now)
                .SetProperty(x => x.LastErrorCode, (string?)null), ct);
        if (affected != 1) throw new InvalidOperationException("Email delivery is not in Processing state.");
    }

    public async Task MarkFailedAsync(Guid id, string errorCode, CancellationToken ct = default)
    {
        var safeCode = string.IsNullOrWhiteSpace(errorCode) ? "DeliveryFailed" : errorCode[..Math.Min(errorCode.Length, 80)];
        var now = DateTime.UtcNow;
        await db.TniReportEmailDeliveries
            .Where(x => x.Id == id && x.Status == TniReportEmailDeliveryStatus.Processing)
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.Status, TniReportEmailDeliveryStatus.Failed)
                .SetProperty(x => x.LastErrorCode, safeCode)
                .SetProperty(x => x.UpdatedAtUtc, now), ct);
    }
}
