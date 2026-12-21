using MediatR;

namespace TNI.Application.Features.Applications.Queries.GetEmployeeReviewStatus;

public sealed record GetEmployeeReviewStatusQuery(Guid ApplicationId, string TraceId)
    : IRequest<EmployeeReviewStatus?>;
