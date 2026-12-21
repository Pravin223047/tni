namespace TNI.Application.Features.Reports.Models;

/// <summary>
/// Internal HR report data. AI findings and policy evaluation are advisory
/// inputs for an authorized human reviewer, never a final HR decision.
/// </summary>
public sealed class HrApplicationReportData
{
    public ApplicationReportData Application { get; init; } = new();

    public string PolicyVersion { get; init; } = string.Empty;

    public bool IsWithinPolicy { get; init; }

    public bool RequiresManualReview { get; init; }

    public int DocumentsAnalyzed { get; init; }

    public int DocumentsMissing { get; init; }

    public IReadOnlyList<ReportFindingData> Findings { get; init; } = [];

    public IReadOnlyList<PolicyFindingReportData> PolicyFindings { get; init; } = [];

    public decimal? IndividualCost { get; init; }

    public int? RetentionPeriodMonths { get; init; }

    public string? RetentionDecision { get; init; }

    public string DecisionAuthorityNotice { get; init; } =
        "This AI-generated assessment is advisory only. It is not an approval or rejection. " +
        "The final organizational decision must be made by an authorized HR reviewer.";
}
