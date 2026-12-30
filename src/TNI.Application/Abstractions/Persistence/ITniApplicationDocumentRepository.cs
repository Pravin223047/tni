using TNI.Domain.Entities;
using TNI.Domain.Enums;

namespace TNI.Application.Abstractions.Persistence;
/// <summary>
/// Defines persistence operations for TNI application documents.
/// </summary>
public interface ITniApplicationDocumentRepository
{
    Task AddAsync(
        TniApplicationDocument document,
        CancellationToken cancellationToken = default);

    Task<TniApplicationDocument?> GetByIdAsync(
        Guid documentId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<TniApplicationDocument>> GetByApplicationIdAsync(
        Guid applicationId,
        CancellationToken cancellationToken = default);

    /// <summary>Tracked load for workflows that mutate document flags (for example replacement activation).</summary>
    Task<IReadOnlyList<TniApplicationDocument>> GetByApplicationIdForUpdateAsync(
        Guid applicationId,
        CancellationToken cancellationToken = default);

    Task<TniApplicationDocument?> GetByApplicationAndTypeAsync(
        Guid applicationId,
        TniDocumentType documentType,
        CancellationToken cancellationToken = default);

    Task RemoveAsync(
        TniApplicationDocument document,
        CancellationToken cancellationToken = default);

    Task<TniApplicationDocument?> GetCurrentByApplicationAndTypeAsync(
        Guid applicationId,
        TniDocumentType documentType,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<TniApplicationDocument>> GetVersionsByApplicationAndTypeAsync(
        Guid applicationId,
        TniDocumentType documentType,
        CancellationToken cancellationToken = default);

    Task<int> GetLatestVersionNumberAsync(
        Guid applicationId,
        TniDocumentType documentType,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<TniApplicationDocument>> GetDocumentsEligibleForRetryAsync(
        DateTime utcNow,
        int batchSize,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<TniApplicationDocument>> GetStaleProcessingDocumentsAsync(
        DateTime processingStartedBefore,
        int batchSize,
        CancellationToken cancellationToken = default);

    Task<bool> TryAcquireAnalysisLeaseAsync(Guid documentId, Guid leaseId, DateTime nowUtc, DateTime expiresAtUtc, CancellationToken cancellationToken = default);
    Task ReleaseAnalysisLeaseAsync(Guid documentId, Guid leaseId, CancellationToken cancellationToken = default);

    Task<bool> TryClaimDocumentForRetryAsync(
        Guid documentId,
        DateTime utcNow,
        int maxAttempts,
        CancellationToken cancellationToken = default);

    Task<bool> TryRefreshProcessingHeartbeatAsync(
        Guid documentId,
        DateTime utcNow,
        CancellationToken cancellationToken = default);
    Task<bool> TryRecoverStaleProcessingDocumentAsync(
        Guid documentId,
        DateTime heartbeatExpiredBefore,
        DateTime utcNow,
        DateTime retryAt,
        int maxAttempts,
        CancellationToken cancellationToken = default);
}
