
namespace TNI.Application.Features.Reports.Models;

public sealed class EmployeeApplicationReportData
{
    public ApplicationReportData Application { get; init; } = new();
    public bool IsWithinPolicy { get; init; }
    public bool RequiresManualReview { get; init; }
    public int DocumentsAnalyzed { get; init; }
    public int DocumentsMissing { get; init; }
    public IReadOnlyList<EmployeeReportFindingData> Findings { get; init; } = [];

    public string Outcome =>
        RequiresManualReview ? "Under Review" :
        (!IsWithinPolicy || DocumentsMissing > 0) ? "Failed" : "Passed";
}
