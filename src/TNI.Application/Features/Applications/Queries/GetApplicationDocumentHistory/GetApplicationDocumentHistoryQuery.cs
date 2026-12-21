using MediatR;
namespace TNI.Application.Features.Applications.Queries.GetApplicationDocumentHistory;
public sealed record GetApplicationDocumentHistoryQuery(Guid ApplicationId)
   : IRequest<IReadOnlyList<ApplicationDocumentHistoryItem>?>;