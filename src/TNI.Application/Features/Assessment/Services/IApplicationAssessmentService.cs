using TNI.Application.Features.Assessment.Models;

namespace TNI.Application.Features.Assessment.Services;

public interface IApplicationAssessmentService
{
    Task<ApplicationAssessmentResult> AssessAsync(Guid applicationId, CancellationToken cancellationToken = default);
}

// Internal application-layer contract; deliberately not registered as an HTTP route.
public interface ISystemApplicationAssessmentService
{
    Task<ApplicationAssessmentResult> AssessAsSystemAsync(Guid applicationId, string correlationId, CancellationToken cancellationToken = default);
}
