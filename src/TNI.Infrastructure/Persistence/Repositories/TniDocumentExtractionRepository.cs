using Microsoft.EntityFrameworkCore;
using TNI.Application.Abstractions.Persistence;
using TNI.Domain.Entities;
using TNI.Infrastructure.Persistence.Context;
namespace TNI.Infrastructure.Persistence.Repositories;

public sealed class TniDocumentExtractionRepository
   : ITniDocumentExtractionRepository
{
    private readonly TNIIntelligenceDbContext _context;
    public TniDocumentExtractionRepository(
        TNIIntelligenceDbContext context)
    {
        _context = context;
    }
    public async Task AddAsync(
        TniDocumentExtraction extraction,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(extraction);
        await _context.Set<TniDocumentExtraction>()
            .AddAsync(extraction, cancellationToken);
    }
    public async Task<IReadOnlyList<TniDocumentExtraction>>
        GetByDocumentIdAsync(
            Guid documentId,
            CancellationToken cancellationToken = default)
    {
        if (documentId == Guid.Empty)
        {
            throw new ArgumentException(
                "A valid document ID is required.",
                nameof(documentId));
        }
        return await _context.Set<TniDocumentExtraction>()
            .AsNoTracking()
            .Where(x => x.DocumentId == documentId)
            .OrderByDescending(x => x.AnalyzedAt)
            .ToListAsync(cancellationToken);
    }
    public async Task<TniDocumentExtraction?>
        GetLatestByDocumentIdAsync(
            Guid documentId,
            CancellationToken cancellationToken = default)
    {
        if (documentId == Guid.Empty)
        {
            throw new ArgumentException(
                "A valid document ID is required.",
                nameof(documentId));
        }
        return await _context.Set<TniDocumentExtraction>()
            .AsNoTracking()
            .Where(x => x.DocumentId == documentId)
            .OrderByDescending(x => x.AnalyzedAt)
            .FirstOrDefaultAsync(cancellationToken);
    }
}