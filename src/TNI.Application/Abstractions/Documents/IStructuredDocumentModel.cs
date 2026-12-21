namespace TNI.Application.Abstractions.Documents;

/// <summary>
/// Provides structured AI model responses without exposing
/// provider-specific SDK types to the Application layer.
/// </summary>

public interface IStructuredDocumentModel
{
    Task<StructuredDocumentModelResponse> GenerateStructuredResponseAsync(
        StructuredDocumentModelRequest request,
        CancellationToken cancellationToken = default);
}