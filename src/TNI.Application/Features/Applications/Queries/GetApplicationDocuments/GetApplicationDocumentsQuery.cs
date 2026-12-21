using MediatR;

namespace TNI.Application.Features.Applications.Queries.GetApplicationDocuments;
public sealed record GetApplicationDocumentsQuery(Guid ApplicationId)
   : IRequest<IReadOnlyList<ApplicationDocumentItem>?>;