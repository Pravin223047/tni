using MediatR;
namespace TNI.Application.Features.DocumentIntelligence.Commands.AnalyzeApplicationDocument;

public sealed record AnalyzeApplicationDocumentCommand(
   Guid ApplicationId,
   Guid DocumentId
) : IRequest<AnalyzeApplicationDocumentResult?>;