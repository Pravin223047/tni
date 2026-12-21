using TNI.Application.Features.Reports.Models;

namespace TNI.Application.Abstractions.Reports;

/// <summary>
/// Builds audience-specific report data from an already-persisted assessment snapshot.
/// Implementations must never execute or recalculate an assessment.
/// </summary>
public interface IApplicationReportDataProvider
{
    Task<EmployeeApplicationReportData> GetEmployeeReportDataAsync(
        Guid assessmentId,
        CancellationToken cancellationToken = default);

    Task<HrApplicationReportData> GetHrReportDataAsync(
        Guid assessmentId,
        CancellationToken cancellationToken = default);
}
