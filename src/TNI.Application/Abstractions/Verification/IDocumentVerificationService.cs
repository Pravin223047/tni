using TNI.Application.Abstractions.Verification;
using TNI.Domain.Entities;

namespace TNI.Application.Abstractions.Verification;
public interface IDocumentVerificationService
{
    Task<DocumentVerificationResult> VerifyAsync(
        TniApplicationDocument document,
        CancellationToken cancellationToken = default);
}