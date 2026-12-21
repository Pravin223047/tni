namespace TNI.Application.Abstractions.Reports;

/// <summary>
/// Creates and persists the employee and HR report artifacts for an existing assessment.
/// This operation does not make or record an HR approval decision.
/// </summary>
public interface IApplicationReportOrchestrator
{
    Task GenerateAllAsync(Guid assessmentId, CancellationToken cancellationToken = default);
}
