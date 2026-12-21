using TNI.Application.Features.Policy.Models;

namespace TNI.Application.Features.Reports.Models;

/// <summary>
/// Policy-rule finding retained for the internal HR report.
/// </summary>
public sealed record PolicyFindingReportData(
    string Code,
    string Rule,
    string Message,
    PolicyFindingSeverity Severity);
