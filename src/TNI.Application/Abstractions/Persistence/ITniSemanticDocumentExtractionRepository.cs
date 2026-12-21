using TNI.Domain.Entities;

namespace TNI.Application.Abstractions.Persistence;

/// <summary>

/// Persistence operations for semantic document extraction history.

/// </summary>

public interface ITniSemanticDocumentExtractionRepository

{

    Task AddAsync(

        TniSemanticDocumentExtraction extraction,

        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<TniSemanticDocumentExtraction>>

        GetByExtractionIdAsync(

            Guid extractionId,

            CancellationToken cancellationToken = default);

    Task<TniSemanticDocumentExtraction?>

        GetLatestByExtractionIdAsync(

            Guid extractionId,

            CancellationToken cancellationToken = default);

}
