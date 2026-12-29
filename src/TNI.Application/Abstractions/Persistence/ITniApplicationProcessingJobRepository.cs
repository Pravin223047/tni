using TNI.Domain.Entities;

namespace TNI.Application.Abstractions.Persistence;

public interface ITniApplicationProcessingJobRepository
{
    Task<TniApplicationProcessingJob> EnqueueAsync(Guid applicationId, string idempotencyKey, int maxAttempts = 5, CancellationToken ct = default);
    Task<TniApplicationProcessingJob?> TryClaimNextAsync(TimeSpan leaseDuration, CancellationToken ct = default);
    Task<bool> RenewLeaseAsync(Guid jobId, Guid leaseToken, TimeSpan leaseDuration, CancellationToken ct = default);
    Task<bool> MarkCompletedAsync(Guid jobId, Guid leaseToken, CancellationToken ct = default);
    Task<bool> MarkFailedAsync(Guid jobId, Guid leaseToken, string errorCode, TimeSpan retryDelay, CancellationToken ct = default);
    Task<bool> UpdateProgressAsync(Guid jobId, Guid leaseToken, int percent, string stage, string? message, CancellationToken ct = default);
    Task<bool> UpdateProgressByApplicationAsync(Guid applicationId, int percent, string stage, string? message, CancellationToken ct = default);
    Task<TniApplicationProcessingJob?> GetLatestByApplicationIdAsync(Guid applicationId, CancellationToken ct = default);
}
