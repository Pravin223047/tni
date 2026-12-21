using Microsoft.EntityFrameworkCore;

using TNI.Application.Abstractions.Persistence;

using TNI.Domain.Entities;

using TNI.Infrastructure.Persistence.Context;

namespace TNI.Infrastructure.Persistence.Repositories;

public sealed class TniSemanticDocumentExtractionRepository

    : ITniSemanticDocumentExtractionRepository

{

    private readonly TNIIntelligenceDbContext _context;

    public TniSemanticDocumentExtractionRepository(

        TNIIntelligenceDbContext context)

    {

        _context = context;

    }

    public async Task AddAsync(

        TniSemanticDocumentExtraction extraction,

        CancellationToken cancellationToken = default)

    {

        await _context.TniSemanticDocumentExtractions.AddAsync(

            extraction,

            cancellationToken);

    }

    public async Task<IReadOnlyList<TniSemanticDocumentExtraction>>

        GetByExtractionIdAsync(

            Guid extractionId,

            CancellationToken cancellationToken = default)

    {

        return await _context.TniSemanticDocumentExtractions

            .AsNoTracking()

            .Where(x => x.ExtractionId == extractionId)

            .OrderByDescending(x => x.AnalyzedAt)

            .ToListAsync(cancellationToken);

    }

    public Task<TniSemanticDocumentExtraction?>

        GetLatestByExtractionIdAsync(

            Guid extractionId,

            CancellationToken cancellationToken = default)

    {

        return _context.TniSemanticDocumentExtractions

            .AsNoTracking()

            .Where(x => x.ExtractionId == extractionId)

            .OrderByDescending(x => x.AnalyzedAt)

            .FirstOrDefaultAsync(cancellationToken);

    }

}
