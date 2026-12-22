using TNI.Application.Abstractions.Verification;

namespace TNI.Application.Features.DocumentVerification;

/// <summary>Trusted application-layer verification entry point for background processing; not an HTTP contract.</summary>
public interface ISystemDocumentVerificationService
{
    Task<DocumentVerificationResult?> VerifyAsSystemAsync(
        Guid applicationId,
        Guid documentId,
        string correlationId,
        CancellationToken cancellationToken = default);
}
