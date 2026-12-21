using TNI.Domain.Entities;
namespace TNI.Application.Abstractions.Persistence;
/// <summary>
/// Defines persistence operations for document extraction history.
/// </summary>
public interface ITniDocumentExtractionRepository
{
    Task AddAsync(
        TniDocumentExtraction extraction,
        CancellationToken cancellationToken = default);
    Task<IReadOnlyList<TniDocumentExtraction>> GetByDocumentIdAsync(
        Guid documentId,
        CancellationToken cancellationToken = default);
    Task<TniDocumentExtraction?> GetLatestByDocumentIdAsync(
        Guid documentId,
        CancellationToken cancellationToken = default);
}