namespace TNI.Application.Abstractions.Reports;

public interface IReportDispatchQueue
{
    Task EnqueueAsync(Guid assessmentId, Guid applicationId, CancellationToken cancellationToken = default);
}
