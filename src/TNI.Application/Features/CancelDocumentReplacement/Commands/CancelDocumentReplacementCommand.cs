using MediatR;
namespace TNI.Application.Features.CancelDocumentReplacement.Commands;
public sealed record CancelDocumentReplacementCommand(
   Guid ApplicationId,
   Guid DocumentId
) : IRequest<bool>;