using MediatR;

namespace TNI.Application.Features.Applications.Queries.GetApplicationDetails;

public sealed record GetApplicationDetailsQuery(

    Guid ApplicationId,

    Guid EmployeeUserId

) : IRequest<ApplicationDetailsResponse?>;
 