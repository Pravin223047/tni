namespace TNI.Application.Abstractions.Email;

public interface IReportEmailDeliveryService
{
    Task SendReportsAsync(Guid assessmentId, CancellationToken cancellationToken = default);
}
