using MediatR;

using TNI.Application.Abstractions.Verification;

namespace TNI.Application.Features.DocumentVerification.Commands.VerifyApplicationDocument;

public sealed record VerifyApplicationDocumentCommand(
    Guid ApplicationId,
    Guid DocumentId
) : IRequest<DocumentVerificationResult?>;
 
