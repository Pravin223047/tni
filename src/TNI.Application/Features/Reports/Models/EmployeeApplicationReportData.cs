namespace TNI.Application.Features.Reports.Models;

/// <summary>
/// Employee-facing report data. Contains employee-visible assessment summary
/// and sanitized findings only; it contains no HR decision fields or internal
/// document identifiers.
/// </summary>
public sealed class EmployeeApplicationReportData
{
    public ApplicationReportData Application { get; init; } = new();

    public bool IsWithinPolicy { get; init; }

    public int DocumentsAnalyzed { get; init; }

    public int DocumentsMissing { get; init; }

    public IReadOnlyList<EmployeeReportFindingData> Findings { get; init; } = [];
}
