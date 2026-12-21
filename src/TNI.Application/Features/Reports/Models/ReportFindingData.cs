using TNI.Application.Features.Assessment.Models;

namespace TNI.Application.Features.Reports.Models;

/// <summary>
/// Full assessment finding for authorized HR reporting.
/// DocumentId and Code are intentionally omitted from employee report findings.
/// </summary>
public sealed record ReportFindingData(
    string Code,
    string Category,
    string Message,
    AssessmentFindingSeverity Severity,
    Guid? DocumentId);
