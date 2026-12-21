namespace TNI.Application.Abstractions.Documents;

public interface IDocumentIntelligenceService
{
    Task<DocumentIntelligenceExtractionResult> AnalyzeLayoutAsync(
        Stream document,
        CancellationToken cancellationToken = default);

    Task<DocumentIntelligenceExtractionResult> AnalyzeReceiptAsync(
        Stream document,
        CancellationToken cancellationToken = default);
}
 