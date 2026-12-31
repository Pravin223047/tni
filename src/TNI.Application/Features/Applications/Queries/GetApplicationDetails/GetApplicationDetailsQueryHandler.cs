using MediatR;

using TNI.Application.Abstractions.Persistence;

namespace TNI.Application.Features.Applications.Queries.GetApplicationDetails;

public sealed class GetApplicationDetailsQueryHandler

    : IRequestHandler<GetApplicationDetailsQuery, ApplicationDetailsResponse?>

{

    private readonly ITniApplicationRepository _repository;

    public GetApplicationDetailsQueryHandler(

        ITniApplicationRepository repository)

    {

        _repository = repository;

    }

    public async Task<ApplicationDetailsResponse?> Handle(

        GetApplicationDetailsQuery request,

        CancellationToken cancellationToken)

    {

        var application = await _repository.GetForEmployeeDetailsAsync(

            request.ApplicationId,

            cancellationToken);

        // Do not disclose applications belonging to another employee.

        if (application is null ||

            (!request.IsExactAdmin && application.EmployeeUserId != request.EmployeeUserId))

        {

            return null;

        }

        return new ApplicationDetailsResponse(

            application.Id,

            application.ApplicationNumber,

            application.Status.ToString(),

            application.CertificationName,

            application.Provider,

            application.ExamCode,

            application.Category,

            application.ExamDate,

            application.Result,

            application.ApprovedAmount,

            application.ApprovalReference,

            application.ApprovalDate,

            application.SponsorshipNotes,

            application.OriginalExamFee,

            application.DiscountAmount,

            application.TaxAmount,

            application.ActualAmountPaid,

            application.PaymentNotes,

            application.ReviewerComments,

            application.CreatedAt,

            application.UpdatedAt

        );

    }

}
 