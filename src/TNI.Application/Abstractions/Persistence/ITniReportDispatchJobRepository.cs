using TNI.Domain.Entities;

namespace TNI.Application.Abstractions.Persistence;

public interface ITniReportDispatchJobRepository
{
    Task<TniReportDispatchJob> EnqueueAsync(Guid assessmentId, Guid applicationId, CancellationToken ct = default);
    Task<TniReportDispatchJob?> GetByAssessmentIdAsync(Guid assessmentId, CancellationToken ct = default);
    Task<TniReportDispatchJob?> TryClaimNextAsync(int maxAttempts, TimeSpan staleLease, CancellationToken ct = default);
    Task MarkCompletedAsync(Guid id, CancellationToken ct = default);
    Task MarkFailedAsync(Guid id, string errorCode, TimeSpan retryDelay, int maxAttempts, CancellationToken ct = default);
    Task<TniReportDispatchJob> RequeueAsync(Guid assessmentId, Guid applicationId, CancellationToken ct = default);
}
