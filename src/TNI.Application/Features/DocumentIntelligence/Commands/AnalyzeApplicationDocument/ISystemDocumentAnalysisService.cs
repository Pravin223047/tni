using TNI.Application.Features.DocumentIntelligence.Commands.AnalyzeApplicationDocument;

namespace TNI.Application.Features.DocumentIntelligence;

/// <summary>Trusted application-layer entry point for background processing. Never expose through HTTP.</summary>
public interface ISystemDocumentAnalysisService
{
    Task<AnalyzeApplicationDocumentResult?> AnalyzeAsSystemAsync(
        Guid applicationId,
        Guid documentId,
        string correlationId,
        CancellationToken cancellationToken = default);

    Task<AnalyzeApplicationDocumentResult?> AnalyzeAsSystemAsync(
        Guid applicationId,
        Guid documentId,
        string correlationId,
        CancellationToken cancellationToken,
        bool forceRefresh) =>
        AnalyzeAsSystemAsync(applicationId, documentId, correlationId, cancellationToken);
}
