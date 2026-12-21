using MediatR;

namespace TNI.Application.Features.ActivateDocumentReplacement.Commands;

public sealed record ActivateDocumentReplacementCommand(
    Guid ApplicationId,
    Guid ReplacementDocumentId
) : IRequest<bool>;