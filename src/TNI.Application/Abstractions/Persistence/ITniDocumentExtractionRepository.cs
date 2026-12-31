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
    // Batch: which of these documents have an extraction (one query,
    // not GetLatestByDocumentIdAsync per document).
    async Task<IReadOnlySet<Guid>> GetAnalysedDocumentIdsAsync(
        IReadOnlyCollection<Guid> documentIds,
        CancellationToken cancellationToken = default)
    {
        var analysed = new HashSet<Guid>();
        foreach (var id in documentIds)
            if (await GetLatestByDocumentIdAsync(id, cancellationToken) is not null)
                analysed.Add(id);
        return analysed;
    }
}