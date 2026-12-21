using TNI.Application.Features.Assessment.Models;

namespace TNI.Application.Features.Assessment.Services;

public interface IApplicationAssessmentService

{

    Task<ApplicationAssessmentResult> AssessAsync(

        Guid applicationId,

        CancellationToken cancellationToken = default);

}
 