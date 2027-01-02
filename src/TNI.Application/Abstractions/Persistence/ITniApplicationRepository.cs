using TNI.Domain.Entities;
using TNI.Domain.Enums;

namespace TNI.Application.Abstractions.Persistence;

public interface ITniApplicationRepository
{
    Task AddAsync(TniApplication application, CancellationToken cancellationToken = default);
    Task<TniApplication?> AddOrGetByIdempotencyAsync(TniApplication application, CancellationToken cancellationToken = default);

    Task<TniApplication?> GetByIdAsync(Guid applicationId, CancellationToken cancellationToken = default);
    Task<TniApplication?> GetForEmployeeDetailsAsync(Guid applicationId, CancellationToken cancellationToken = default);

    Task<TniApplication?> GetByEmployeeAndIdempotencyKeyAsync(Guid employeeUserId, Guid idempotencyKey, CancellationToken cancellationToken = default);

    Task<TniApplication?> GetByApplicationNumberAsync(string applicationNumber, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<TniApplication>> GetByEmployeeUserIdAsync(Guid employeeUserId, CancellationToken cancellationToken = default);

    Task<TrainingApplicationStatus?> GetTrainingSponsorshipStatusAsync(Guid employeeUserId, string sponsorshipReference, CancellationToken cancellationToken = default) => Task.FromResult<TrainingApplicationStatus?>(null);
    Task<IReadOnlyList<TniApplication>> GetApplicationsNeedingProcessingAsync(
        DateTime? afterCreatedAtUtc,
        Guid? afterApplicationId,
        int batchSize,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<TniApplication>> GetStaleIncompleteSubmissionsAsync(
        DateTime createdBeforeUtc,
        int batchSize,
        CancellationToken cancellationToken = default);
}