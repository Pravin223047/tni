using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using TNI.Application.Abstractions.Persistence;
using TNI.Domain.Entities;
using TNI.Infrastructure.Persistence.Context;

namespace TNI.Infrastructure.Persistence.Repositories;
public sealed class TniApplicationAssessmentRepository : ITniApplicationAssessmentRepository
{
    private readonly TNIIntelligenceDbContext _context;
    public TniApplicationAssessmentRepository(TNIIntelligenceDbContext context)
    {
        _context = context;
    }
    public async Task<TniApplicationAssessment?> AddOrGetExistingAsync(TniApplicationAssessment assessment, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(assessment);
        await _context.TniApplicationAssessments.AddAsync(assessment, cancellationToken);
        try
        {
            await _context.SaveChangesAsync(cancellationToken);
            return assessment;
        }
        catch (DbUpdateException exception) when (IsUniqueConstraintViolation(exception))
        {
            _context.Entry(assessment).State = EntityState.Detached;
            var existing = await GetByFingerprintAsync(
                assessment.ApplicationId,
                assessment.EvidenceFingerprint,
                assessment.PolicyVersion,
                cancellationToken);
            if (existing is not null)
            {
                return existing;
            }
            throw;
        }
    }
    public Task<TniApplicationAssessment?> GetByFingerprintAsync(
        Guid applicationId,
        string evidenceFingerprint,
        string policyVersion,
        CancellationToken cancellationToken = default)
    {
        return _context.TniApplicationAssessments
            .AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.ApplicationId == applicationId &&
                     x.EvidenceFingerprint == evidenceFingerprint &&
                     x.PolicyVersion == policyVersion,
                cancellationToken);

    }
    public async Task<IReadOnlyList<TniApplicationAssessment>> GetHistoryAsync(
        Guid applicationId,
        CancellationToken cancellationToken = default)
    {
        if (applicationId == Guid.Empty)
        {
            throw new ArgumentException("A valid application ID is required.", nameof(applicationId));
        }
        return await _context.TniApplicationAssessments
            .AsNoTracking()
            .Where(x => x.ApplicationId == applicationId)
            .OrderByDescending(x => x.AssessedAt)
            .ToListAsync(cancellationToken);
    }
    public Task<TniApplicationAssessment?> GetByIdAsync(Guid assessmentId, CancellationToken cancellationToken = default)
    {
        if (assessmentId == Guid.Empty)
        {
            throw new ArgumentException("A valid assessment ID is required.", nameof(assessmentId));
        }
        return _context.TniApplicationAssessments
            .AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.Id == assessmentId,
                cancellationToken);
    }
    private static bool IsUniqueConstraintViolation(DbUpdateException exception)
    {
        var sqlException = exception.GetBaseException() as SqlException;
        return sqlException?.Number is 2601 or 2627;
    }
}
