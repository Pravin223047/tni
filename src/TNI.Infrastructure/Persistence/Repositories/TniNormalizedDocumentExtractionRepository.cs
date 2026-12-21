using Microsoft.EntityFrameworkCore;
using TNI.Application.Abstractions.Persistence;
using TNI.Domain.Entities;
using TNI.Infrastructure.Persistence.Context;
namespace TNI.Infrastructure.Persistence.Repositories;

public sealed class TniNormalizedDocumentExtractionRepository
   : ITniNormalizedDocumentExtractionRepository
{
    private readonly TNIIntelligenceDbContext _context;
    public TniNormalizedDocumentExtractionRepository(
        TNIIntelligenceDbContext context)
    {
        _context = context;
    }
    public async Task AddAsync(
        TniNormalizedDocumentExtraction extraction,
        CancellationToken cancellationToken = default)
    {
        await _context.TniNormalizedDocumentExtractions.AddAsync(
            extraction,
            cancellationToken);
    }
    public Task<TniNormalizedDocumentExtraction?> GetByExtractionIdAsync(
        Guid extractionId,
        CancellationToken cancellationToken = default)
    {
        return _context.TniNormalizedDocumentExtractions
            .AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.ExtractionId == extractionId,
                cancellationToken);
    }
}