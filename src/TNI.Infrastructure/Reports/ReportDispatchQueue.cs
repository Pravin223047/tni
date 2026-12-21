using TNI.Application.Abstractions.Persistence;
using TNI.Application.Abstractions.Reports;

namespace TNI.Infrastructure.Reports;

public sealed class ReportDispatchQueue(ITniReportDispatchJobRepository repository) : IReportDispatchQueue
{
    public Task EnqueueAsync(Guid assessmentId, Guid applicationId, CancellationToken cancellationToken = default) =>
        repository.EnqueueAsync(assessmentId, applicationId, cancellationToken);
}
