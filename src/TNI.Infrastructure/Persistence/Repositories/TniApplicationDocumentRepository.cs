using Microsoft.EntityFrameworkCore;
using TNI.Application.Abstractions.Persistence;
using TNI.Domain.Entities;
using TNI.Domain.Enums;
using TNI.Infrastructure.Persistence.Context;

namespace TNI.Infrastructure.Persistence.Repositories;

/// <summary>
/// Entity Framework Core implementation of the TNI application document repository.
/// </summary>
public sealed class TniApplicationDocumentRepository
    : ITniApplicationDocumentRepository
{
    private readonly TNIIntelligenceDbContext _context;

    public TniApplicationDocumentRepository(TNIIntelligenceDbContext context)
    {
        _context = context;
    }

    /// <summary>
    /// Adds document metadata to the current database context.
    /// </summary>
    public async Task AddAsync(
        TniApplicationDocument document,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);

        await _context.TniApplicationDocuments.AddAsync(
            document,
            cancellationToken);
    }

    /// <summary>
    /// Retrieves a document using its unique identifier.
    /// </summary>
    public async Task<TniApplicationDocument?> GetByIdAsync(
        Guid documentId,
        CancellationToken cancellationToken = default)
    {
        if (documentId == Guid.Empty)
        {
            throw new ArgumentException(
                "A valid document ID is required.",
                nameof(documentId));
        }

        return await _context.TniApplicationDocuments
            .FirstOrDefaultAsync(
                document => document.Id == documentId,
                cancellationToken);
    }

    /// <summary>
    /// Retrieves all documents belonging to an application.
    /// </summary>
    public async Task<IReadOnlyList<TniApplicationDocument>>
        GetByApplicationIdAsync(
            Guid applicationId,
            CancellationToken cancellationToken = default)
    {
        if (applicationId == Guid.Empty)
        {
            throw new ArgumentException(
                "A valid application ID is required.",
                nameof(applicationId));
        }

        return await _context.TniApplicationDocuments
            .AsNoTracking()
            .Where(document => document.ApplicationId == applicationId)
            .OrderBy(document => document.DocumentType)
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Retrieves tracked documents so flag changes (current/pending
    /// replacement) are persisted by SaveChanges. The read-only
    /// GetByApplicationIdAsync is AsNoTracking; mutating those entities
    /// silently never reached the database, leaving a verified v2
    /// labelled pending while v1 stayed current.
    /// </summary>
    public async Task<IReadOnlyList<TniApplicationDocument>>
        GetByApplicationIdForUpdateAsync(
            Guid applicationId,
            CancellationToken cancellationToken = default)
    {
        if (applicationId == Guid.Empty)
            throw new ArgumentException("A valid application ID is required.", nameof(applicationId));
        return await _context.TniApplicationDocuments
            .Where(document => document.ApplicationId == applicationId)
            .OrderBy(document => document.DocumentType)
            .ThenBy(document => document.VersionNumber)
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Retrieves a specific document type for an application.
    /// </summary>
    public async Task<TniApplicationDocument?> GetByApplicationAndTypeAsync(
        Guid applicationId,
        TniDocumentType documentType,
        CancellationToken cancellationToken = default)
    {
        if (applicationId == Guid.Empty)
        {
            throw new ArgumentException(
                "A valid application ID is required.",
                nameof(applicationId));
        }

        if (!Enum.IsDefined(typeof(TniDocumentType), documentType))
        {
            throw new ArgumentOutOfRangeException(
                nameof(documentType),
                "Invalid document type.");
        }

        return await _context.TniApplicationDocuments
            .FirstOrDefaultAsync(
                document =>
                    document.ApplicationId == applicationId
                    && document.DocumentType == documentType
                    && document.IsCurrent,
                cancellationToken);
    }

    /// <summary>
    /// Removes document metadata from the current database context.
    /// Physical file deletion is handled separately by storage services.
    /// </summary>
    public Task RemoveAsync(
        TniApplicationDocument document,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        cancellationToken.ThrowIfCancellationRequested();

        _context.TniApplicationDocuments.Remove(document);
        return Task.CompletedTask;
    }

    /// <summary>
    /// Retrieves the current active document for an application and document type.
    /// </summary>
    public async Task<TniApplicationDocument?> GetCurrentByApplicationAndTypeAsync(
            Guid applicationId,
            TniDocumentType documentType,
            CancellationToken cancellationToken = default)
    {
        if (applicationId == Guid.Empty)
        {
            throw new ArgumentException(
                "A valid application ID is required.",
                nameof(applicationId));
        }

        if (!Enum.IsDefined(typeof(TniDocumentType), documentType))
        {
            throw new ArgumentOutOfRangeException(
                nameof(documentType),
                "Invalid document type.");
        }

        return await _context.TniApplicationDocuments
            .FirstOrDefaultAsync(
                document =>
                    document.ApplicationId == applicationId
                    && document.DocumentType == documentType
                    && document.IsCurrent,
                cancellationToken);
    }

    /// <summary>
    /// Retrieves all versions of a document, newest version first.
    /// </summary>
    public async Task<IReadOnlyList<TniApplicationDocument>> GetVersionsByApplicationAndTypeAsync(
            Guid applicationId,
            TniDocumentType documentType,
            CancellationToken cancellationToken = default)
    {
        if (applicationId == Guid.Empty)
        {
            throw new ArgumentException(
                "A valid application ID is required.",
                nameof(applicationId));
        }

        if (!Enum.IsDefined(typeof(TniDocumentType), documentType))
        {
            throw new ArgumentOutOfRangeException(
                nameof(documentType),
                "Invalid document type.");
        }

        return await _context.TniApplicationDocuments
            .AsNoTracking()
            .Where(document =>
                document.ApplicationId == applicationId
                && document.DocumentType == documentType)
            .OrderByDescending(document => document.VersionNumber)
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Retrieves the latest version number for a document type.
    /// Returns zero when no document exists.
    /// </summary>
    public async Task<int> GetLatestVersionNumberAsync(
        Guid applicationId,
        TniDocumentType documentType,
        CancellationToken cancellationToken = default)
    {
        if (applicationId == Guid.Empty)
        {
            throw new ArgumentException(
                "A valid application ID is required.",
                nameof(applicationId));
        }

        if (!Enum.IsDefined(typeof(TniDocumentType), documentType))
        {
            throw new ArgumentOutOfRangeException(
                nameof(documentType),
                "Invalid document type.");
        }

        var latestVersion = await _context.TniApplicationDocuments
            .Where(document =>
                document.ApplicationId == applicationId
                && document.DocumentType == documentType)
            .Select(document => (int?)document.VersionNumber)
            .MaxAsync(cancellationToken);

        return latestVersion ?? 0;
    }

    public async Task<bool> TryAcquireAnalysisLeaseAsync(Guid documentId, Guid leaseId, DateTime nowUtc, DateTime expiresAtUtc, CancellationToken cancellationToken = default)
    {
        if (documentId == Guid.Empty || leaseId == Guid.Empty || expiresAtUtc <= nowUtc) throw new ArgumentException("A valid document analysis lease is required.");
        var affected = await _context.TniApplicationDocuments
            .Where(x => x.Id == documentId && (x.AnalysisLeaseId == null || x.AnalysisLeaseExpiresAtUtc <= nowUtc))
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(x => x.AnalysisLeaseId, leaseId)
                .SetProperty(x => x.AnalysisLeaseExpiresAtUtc, expiresAtUtc), cancellationToken);
        return affected == 1;
    }

    public async Task ReleaseAnalysisLeaseAsync(Guid documentId, Guid leaseId, CancellationToken cancellationToken = default)
    {
        await _context.TniApplicationDocuments
            .Where(x => x.Id == documentId && x.AnalysisLeaseId == leaseId)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(x => x.AnalysisLeaseId, (Guid?)null)
                .SetProperty(x => x.AnalysisLeaseExpiresAtUtc, (DateTime?)null), cancellationToken);
    }

    /// <summary>
    /// Retrieves failed documents that are eligible for automatic retry.
    /// </summary>
    public async Task<IReadOnlyList<TniApplicationDocument>>
    GetDocumentsEligibleForRetryAsync(
        DateTime utcNow,
        int batchSize,
        CancellationToken cancellationToken = default)
    {
        if (utcNow == default)
        {
            throw new ArgumentException(
                "A valid UTC date and time is required.",
                nameof(utcNow));
        }
        if (batchSize <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(batchSize),
                "Batch size must be greater than zero.");
        }
        return await _context.TniApplicationDocuments
            .AsNoTracking()
            .Where(document =>
                document.VerificationStatus == DocumentVerificationStatus.Failed
        && document.NextRetryAt != null
        && document.NextRetryAt <= utcNow)
            .OrderBy(document => document.NextRetryAt)
            .Take(batchSize)
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Retrieves documents that have remained in Processing
    /// beyond the specified cutoff time.
    /// </summary>

    public async Task<IReadOnlyList<TniApplicationDocument>> GetStaleProcessingDocumentsAsync(
       DateTime processingStartedBefore,
       int batchSize,
       CancellationToken cancellationToken = default)
    {
        if (processingStartedBefore == default)
        {
            throw new ArgumentException(
                "A valid processing cutoff time is required.",
                nameof(processingStartedBefore));
        }
        if (batchSize <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(batchSize),
                "Batch size must be greater than zero.");
        }
        return await _context.TniApplicationDocuments
            .AsNoTracking()
            .Where(document =>
                document.VerificationStatus == DocumentVerificationStatus.Processing
     && document.ProcessingHeartbeatAt != null
     && document.ProcessingHeartbeatAt <= processingStartedBefore)
            .OrderBy(document => document.ProcessingHeartbeatAt)
            .Take(batchSize)
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Atomically claims a failed document for retry processing.
    /// Only one worker can successfully claim an eligible document.
    /// </summary>
    public async Task<bool> TryClaimDocumentForRetryAsync(
       Guid documentId,
       DateTime utcNow,
       int maxAttempts,
       CancellationToken cancellationToken = default)
    {
        if (documentId == Guid.Empty)
        {
            throw new ArgumentException(
                "A valid document ID is required.",
                nameof(documentId));
        }
        if (utcNow == default)
        {
            throw new ArgumentException(
                "A valid UTC date and time is required.",
                nameof(utcNow));
        }
        if (maxAttempts <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(maxAttempts),
                "Maximum attempts must be greater than zero.");
        }
        var affectedRows = await _context.TniApplicationDocuments
            .Where(document =>
                document.Id == documentId
     && document.VerificationStatus == DocumentVerificationStatus.Failed
     && document.NextRetryAt != null
     && document.NextRetryAt <= utcNow
     && document.ProcessingAttemptCount < maxAttempts)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(
                        document => document.VerificationStatus,
                        DocumentVerificationStatus.Processing)
                    .SetProperty(
                        document => document.ProcessingAttemptCount,
                        document => document.ProcessingAttemptCount + 1)
                    .SetProperty(
                        document => document.ProcessingStartedAt,
                        (DateTime?)utcNow)
                    .SetProperty(
                        document => document.ProcessingHeartbeatAt,
                        (DateTime?)utcNow)
                    .SetProperty(
                        document => document.NextRetryAt,
                        (DateTime?)null)
                    .SetProperty(
                        document => document.UpdatedAt,
                        utcNow),
                cancellationToken);
        return affectedRows == 1;
    }

    /// <summary>
    /// Atomically refreshes the heartbeat of a document currently being processed.
    /// </summary>
    public async Task<bool> TryRefreshProcessingHeartbeatAsync(
        Guid documentId,
        DateTime utcNow,
        CancellationToken cancellationToken = default)
    {
        if (documentId == Guid.Empty)
        {
            throw new ArgumentException(
                "A valid document ID is required.",
                nameof(documentId));
        }
        if (utcNow == default)
        {
            throw new ArgumentException(
                "A valid UTC date and time is required.",
                nameof(utcNow));
        }

        var affectedRows = await _context.TniApplicationDocuments
            .Where(document =>
                document.Id == documentId
                && document.VerificationStatus == DocumentVerificationStatus.Processing
                && document.ProcessingHeartbeatAt != null)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(
                        document => document.ProcessingHeartbeatAt,
                        (DateTime?)utcNow)
                    .SetProperty(
                        document => document.UpdatedAt,
                        utcNow),
                cancellationToken);
        return affectedRows == 1;
    }

    /// <summary>
    /// Atomically recovers a document whose processing heartbeat has expired.
    /// </summary>
    public async Task<bool> TryRecoverStaleProcessingDocumentAsync(
        Guid documentId,
        DateTime heartbeatExpiredBefore,
        DateTime utcNow,
        DateTime retryAt,
        int maxAttempts,
        CancellationToken cancellationToken = default)
    {
        if (documentId == Guid.Empty)
        {
            throw new ArgumentException(
                "A valid document ID is required.",
                nameof(documentId));
        }
        if (heartbeatExpiredBefore == default || utcNow == default)
        {
            throw new ArgumentException(
                "Valid UTC timestamps are required.");
        }
        if (maxAttempts <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(maxAttempts),
                "Maximum attempts must be greater than zero.");
        }
        var failureReason =
            "Document processing was interrupted or its processing lease expired.";

        var affectedRows = await _context.TniApplicationDocuments
            .Where(document =>
                document.Id == documentId
                && document.VerificationStatus == DocumentVerificationStatus.Processing
                && document.ProcessingHeartbeatAt != null
                && document.ProcessingHeartbeatAt <= heartbeatExpiredBefore)

            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(
                        document => document.VerificationStatus,
                        DocumentVerificationStatus.Failed)
                    .SetProperty(
                        document => document.LastFailureAt,
                        (DateTime?)utcNow)
                    .SetProperty(
                        document => document.LastFailureReason,
                        failureReason)
                    .SetProperty(
                        document => document.ProcessingStartedAt,
                        (DateTime?)null)
                    .SetProperty(
                        document => document.ProcessingHeartbeatAt,
                        (DateTime?)null)
                    .SetProperty(
                        document => document.NextRetryAt,
                        document => document.ProcessingAttemptCount < maxAttempts
                            ? (DateTime?)retryAt
                            : null)
                    .SetProperty(
                        document => document.UpdatedAt,
                        utcNow),
                cancellationToken);
        return affectedRows == 1;
    }

}
