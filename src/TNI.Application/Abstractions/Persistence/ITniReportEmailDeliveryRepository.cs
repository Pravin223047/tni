using TNI.Domain.Entities;
using TNI.Domain.Enums;

namespace TNI.Application.Abstractions.Persistence;

public interface ITniReportEmailDeliveryRepository
{
    Task<TniReportEmailDelivery> GetOrCreateAsync(Guid reportId, Guid? recipientUserId, string recipientEmail, TniReportType reportType, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<TniReportEmailDelivery>> GetByReportIdAsync(Guid reportId, CancellationToken cancellationToken = default);
    Task<bool> TryClaimAsync(Guid deliveryId, CancellationToken cancellationToken = default);
    Task MarkSentAsync(Guid deliveryId, CancellationToken cancellationToken = default);
    Task MarkFailedAsync(Guid deliveryId, string errorCode, CancellationToken cancellationToken = default);
}
