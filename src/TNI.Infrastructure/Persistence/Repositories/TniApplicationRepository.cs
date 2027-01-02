using Microsoft.EntityFrameworkCore;
using TNI.Application.Abstractions.Persistence;
using TNI.Domain.Entities;
using TNI.Infrastructure.Persistence.Context;
using TNI.Domain.Enums;
namespace TNI.Infrastructure.Persistence.Repositories;

/// <summary>
/// Entity Framework Core implementation of the TNI application repository.
/// </summary>

public sealed class TniApplicationRepository : ITniApplicationRepository
{
    private readonly TNIIntelligenceDbContext _context;
    public TniApplicationRepository(TNIIntelligenceDbContext context)
    {
        _context = context;
    }

    /// <summary>
    /// Adds a new application to the current database context.
    /// Saving is handled separately through Unit of Work.
    /// </summary>

    public async Task AddAsync(
        TniApplication application,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(application);
        await _context.Set<TniApplication>()
            .AddAsync(application, cancellationToken);
    }

    public async Task<TrainingApplicationStatus?> GetTrainingSponsorshipStatusAsync(
        Guid employeeUserId, string sponsorshipReference, CancellationToken cancellationToken = default)
    {
        var reference = sponsorshipReference.Trim();
        return await _context.TrainingApplications.AsNoTracking()
            .Where(x => x.EmployeeUserId == employeeUserId && x.SponsorshipReference == reference)
            .Select(x => (TrainingApplicationStatus?)x.Status)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<TniApplication?> GetByEmployeeAndIdempotencyKeyAsync(Guid employeeUserId, Guid idempotencyKey, CancellationToken cancellationToken = default)
    {
        return await _context.TniApplications.AsNoTracking().FirstOrDefaultAsync(
            x => x.EmployeeUserId == employeeUserId && x.IdempotencyKey == idempotencyKey, cancellationToken);
    }

    public async Task<TniApplication?> AddOrGetByIdempotencyAsync(TniApplication application, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(application);
        await _context.TniApplications.AddAsync(application, cancellationToken);
        try
        {
            await _context.SaveChangesAsync(cancellationToken);
            return application;
        }
        catch (DbUpdateException)
        {
            _context.Entry(application).State = EntityState.Detached;
            var winner = await _context.TniApplications.AsNoTracking().FirstOrDefaultAsync(
                x => x.EmployeeUserId == application.EmployeeUserId && x.IdempotencyKey == application.IdempotencyKey,
                cancellationToken);
            if (winner is not null) return winner;
            throw;
        }
    }

    /// <summary>
    /// Retrieves an application by its unique identifier.
    /// Includes its associated documents.
    /// The entity remains tracked for subsequent updates.
    /// </summary>

    public async Task<TniApplication?> GetByIdAsync(
        Guid applicationId,
        CancellationToken cancellationToken = default)
    {
        return await _context.Set<TniApplication>()
            .Include(application => application.Documents)
            .FirstOrDefaultAsync(
                application => application.Id == applicationId,
                cancellationToken);
    }

    /// <summary>
    /// Retrieves an application using its application number.
    /// Includes its associated documents.
    /// </summary>

    /// <summary>Loads the application aggregate without eagerly loading documents for the employee details view.</summary>
    public async Task<TniApplication?> GetForEmployeeDetailsAsync(Guid applicationId, CancellationToken cancellationToken = default)
    {
        return await _context.TniApplications.AsNoTracking()
            .FirstOrDefaultAsync(application => application.Id == applicationId, cancellationToken);
    }

    public async Task<TniApplication?> GetByApplicationNumberAsync(
        string applicationNumber,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(applicationNumber);
        return await _context.Set<TniApplication>()
            .Include(application => application.Documents)
            .FirstOrDefaultAsync(
                application => application.ApplicationNumber == applicationNumber,
                cancellationToken);
    }

    /// <summary>
    /// Retrieves all applications belonging to an employee.
    /// Uses no-tracking queries for read-only listing.
    /// </summary>

    public async Task<IReadOnlyList<TniApplication>>
        GetByEmployeeUserIdAsync(
            Guid employeeUserId,
            CancellationToken cancellationToken = default)
    {
        return await _context.Set<TniApplication>()
            .AsNoTracking()
            .Where(application =>
                application.EmployeeUserId == employeeUserId)
            .OrderByDescending(application => application.CreatedAt)
            .ToListAsync(cancellationToken);
    }



    /// <summary>Returns fully-documented Submitted/DocumentReviewRequired claims without a live processing job.</summary>
    public async Task<IReadOnlyList<TniApplication>> GetApplicationsNeedingProcessingAsync(
        DateTime? afterCreatedAtUtc, Guid? afterApplicationId, int batchSize, CancellationToken cancellationToken = default)
    {
        if (batchSize <= 0) throw new ArgumentOutOfRangeException(nameof(batchSize));
        var query = _context.TniApplications.AsNoTracking()
            .Where(application =>
                // Any open claim with a pending replacement that can progress
                // automatically recovers, not only already-Verified v2 on
                // UnderReview. Stable RequiresReview/Rejected waiting states
                // are excluded to avoid two-minute requeue loops.
                ((application.Status == TNI.Domain.Enums.TniApplicationStatus.Submitted ||
                  application.Status == TNI.Domain.Enums.TniApplicationStatus.DocumentReviewRequired ||
                  application.Status == TNI.Domain.Enums.TniApplicationStatus.UnderReview ||
                  application.Status == TNI.Domain.Enums.TniApplicationStatus.InformationRequested) &&
                 _context.TniApplicationDocuments.Any(document => document.ApplicationId == application.Id &&
                    document.IsPendingReplacement &&
                    (document.VerificationStatus == DocumentVerificationStatus.Verified ||
                     document.VerificationStatus == DocumentVerificationStatus.Pending ||
                     document.VerificationStatus == DocumentVerificationStatus.Processing ||
                     document.VerificationStatus == DocumentVerificationStatus.Failed)))
                || application.Status == TNI.Domain.Enums.TniApplicationStatus.Submitted
                || (application.Status == TNI.Domain.Enums.TniApplicationStatus.DocumentReviewRequired &&
                    !_context.TniApplicationDocuments.Any(document => document.ApplicationId == application.Id &&
                        (document.IsCurrent || document.IsPendingReplacement) &&
                        (document.VerificationStatus == DocumentVerificationStatus.RequiresReview ||
                         document.VerificationStatus == DocumentVerificationStatus.Rejected))))
            // Required types may be current or pending replacement; legacy
            // duplicate/missing-current rows must not strand recovery.
            .Where(application =>
                _context.TniApplicationDocuments.Any(document => document.ApplicationId == application.Id &&
                    (document.IsCurrent || document.IsPendingReplacement) &&
                    document.DocumentType == TniDocumentType.SponsorshipApprovalLetter) &&
                _context.TniApplicationDocuments.Any(document => document.ApplicationId == application.Id &&
                    (document.IsCurrent || document.IsPendingReplacement) &&
                    document.DocumentType == TniDocumentType.BankStatement) &&
                _context.TniApplicationDocuments.Any(document => document.ApplicationId == application.Id &&
                    (document.IsCurrent || document.IsPendingReplacement) &&
                    document.DocumentType == TniDocumentType.ExamPaymentReceipt) &&
                _context.TniApplicationDocuments.Any(document => document.ApplicationId == application.Id &&
                    (document.IsCurrent || document.IsPendingReplacement) &&
                    document.DocumentType == TniDocumentType.ExamCertificate))
            .Where(application => !_context.TniApplicationProcessingJobs.Any(job =>
                job.ApplicationId == application.Id &&
                (job.Status == TniProcessingJobStatus.Pending || job.Status == TniProcessingJobStatus.Processing || job.Status == TniProcessingJobStatus.RetryScheduled)));
        if (afterCreatedAtUtc.HasValue && afterApplicationId.HasValue)
            query = query.Where(application => application.CreatedAt > afterCreatedAtUtc.Value ||
                (application.CreatedAt == afterCreatedAtUtc.Value && application.Id.CompareTo(afterApplicationId.Value) > 0));
        return await query.OrderBy(application => application.CreatedAt).ThenBy(application => application.Id)
            .Take(batchSize).ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Returns old submitted applications that are missing one or more current required documents.
    /// This is diagnostic only; no application or document is modified or deleted.
    /// </summary>
    public async Task<IReadOnlyList<TniApplication>> GetStaleIncompleteSubmissionsAsync(
        DateTime createdBeforeUtc,
        int batchSize,
        CancellationToken cancellationToken = default)
    {
        if (createdBeforeUtc == default)
            throw new ArgumentException("A valid UTC cutoff is required.", nameof(createdBeforeUtc));
        if (batchSize <= 0)
            throw new ArgumentOutOfRangeException(nameof(batchSize));

        return await _context.TniApplications
            .AsNoTracking()
            .Include(application => application.Documents)
            .Where(application => application.Status == TNI.Domain.Enums.TniApplicationStatus.Submitted
                && application.CreatedAt < createdBeforeUtc)
            .OrderBy(application => application.CreatedAt)
            .Take(batchSize)
            .ToListAsync(cancellationToken);
    }
}
 