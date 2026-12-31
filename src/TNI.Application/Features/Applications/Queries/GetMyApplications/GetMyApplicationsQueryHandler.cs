using MediatR;

using TNI.Application.Abstractions.Persistence;

namespace TNI.Application.Features.Applications.Queries.GetMyApplications;

public sealed class GetMyApplicationsQueryHandler

    : IRequestHandler<GetMyApplicationsQuery,

        IReadOnlyList<MyApplicationResponse>>

{

    private readonly ITniApplicationRepository _repository;

    public GetMyApplicationsQueryHandler(

        ITniApplicationRepository repository)

    {

        _repository = repository;

    }

    public async Task<IReadOnlyList<MyApplicationResponse>> Handle(

        GetMyApplicationsQuery request,

        CancellationToken cancellationToken)

    {

        var applications =

            await _repository.GetByEmployeeUserIdAsync(

                request.EmployeeUserId,

                cancellationToken);

        return applications

            .Select(application => new MyApplicationResponse(

                application.Id,

                application.ApplicationNumber,

                application.CertificationName,

                application.Provider,

                application.ExamCode,

                application.CreatedAt,

                application.Status.ToString(),
                application.ApprovedAmount,
                application.ActualAmountPaid,
                application.ApprovalReference,
                application.Category

            ))

            .ToList();

    }

}
 