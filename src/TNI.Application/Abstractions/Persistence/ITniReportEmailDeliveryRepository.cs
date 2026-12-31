using TNI.Domain.Entities;
using TNI.Domain.Enums;

namespace TNI.Application.Abstractions.Persistence;

public interface ITniReportEmailDeliveryRepository
{
    Task<TniReportEmailDelivery> GetOrCreateAsync(Guid reportId, Guid? recipientUserId, string recipientEmail, TniReportType reportType, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<TniReportEmailDelivery>> GetByReportIdAsync(Guid reportId, CancellationToken cancellationToken = default);
    // Batch: deliveries for many reports in one query.
    async Task<IReadOnlyList<TniReportEmailDelivery>> GetByReportIdsAsync(
        IReadOnlyCollection<Guid> reportIds, CancellationToken cancellationToken = default)
    {
        var rows = new List<TniReportEmailDelivery>();
        foreach (var id in reportIds) rows.AddRange(await GetByReportIdAsync(id, cancellationToken));
        return rows;
    }
    Task<bool> TryClaimAsync(Guid deliveryId, CancellationToken cancellationToken = default);
    Task MarkSentAsync(Guid deliveryId, CancellationToken cancellationToken = default);
    Task MarkFailedAsync(Guid deliveryId, string errorCode, CancellationToken cancellationToken = default);
}
