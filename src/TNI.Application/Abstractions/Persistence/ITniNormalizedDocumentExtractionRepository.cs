using TNI.Domain.Entities;

namespace TNI.Application.Abstractions.Persistence;

public interface ITniNormalizedDocumentExtractionRepository

{

    Task AddAsync(

        TniNormalizedDocumentExtraction extraction,

        CancellationToken cancellationToken = default);

    Task<TniNormalizedDocumentExtraction?> GetByExtractionIdAsync(

        Guid extractionId,

        CancellationToken cancellationToken = default);

}
