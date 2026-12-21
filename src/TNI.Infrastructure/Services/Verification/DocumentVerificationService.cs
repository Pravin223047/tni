using TNI.Application.Abstractions.Verification;
using TNI.Domain.Entities;
using TNI.Domain.Enums;

namespace TNI.Infrastructure.Services.Verification;

public sealed class DocumentVerificationService
    : IDocumentVerificationService
{
    public Task<DocumentVerificationResult> VerifyAsync(
        TniApplicationDocument document,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        cancellationToken.ThrowIfCancellationRequested();

        return Task.FromResult(
            new DocumentVerificationResult(
                DocumentVerificationStatus.RequiresReview,
                "Automated verification is not configured; manual review is required."));
    }
}
