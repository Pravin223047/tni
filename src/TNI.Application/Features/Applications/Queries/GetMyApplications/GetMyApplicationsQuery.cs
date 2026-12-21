using MediatR;

namespace TNI.Application.Features.Applications.Queries.GetMyApplications;

public sealed record GetMyApplicationsQuery(Guid EmployeeUserId)
    : IRequest<IReadOnlyList<MyApplicationResponse>>;
