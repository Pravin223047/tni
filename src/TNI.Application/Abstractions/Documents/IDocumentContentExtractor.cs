namespace TNI.Application.Abstractions.Documents;

/// <summary>
/// Extracts readable document content without exposing provider-specific SDK types.
/// Infrastructure implementations are responsible for selecting the appropriate
/// extraction model for the requested purpose.
/// </summary>
public interface IDocumentContentExtractor
{
    Task<DocumentContentExtractionResult> ExtractAsync(
        Stream document,
        DocumentExtractionPurpose purpose,
        CancellationToken cancellationToken = default);
}
