using TNI.Domain.Enums;
namespace TNI.Application.Abstractions.Documents;
/// <summary>
/// Identifies business-relevant information from provider-independent
/// document content. Implementations belong in Infrastructure.
/// </summary>
public interface IDocumentSemanticExtractor
{
    Task<SemanticDocumentExtractionResult> ExtractAsync(
        TniDocumentType documentType,
        DocumentContent content,
        CancellationToken cancellationToken = default);
}