using TNI.Application.Features.Assessment.Models;

namespace TNI.Application.Features.Reports.Models;

/// <summary>
/// Employee-safe finding. Internal finding codes and document database IDs
/// are not exposed in the employee report contract.
/// </summary>
public sealed record EmployeeReportFindingData(
    string Category,
    string Message,
    AssessmentFindingSeverity Severity);
