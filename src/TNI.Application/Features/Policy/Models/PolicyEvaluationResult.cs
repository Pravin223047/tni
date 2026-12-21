namespace TNI.Application.Features.Policy.Models;

public sealed class PolicyEvaluationResult

{

    public bool IsWithinPolicy { get; init; }

    public bool RequiresManualReview { get; init; }

    public decimal? IndividualCost { get; init; }

    public int? RetentionPeriodMonths { get; init; }

    public string? RetentionDecision { get; init; }

    public List<PolicyFinding> Findings { get; init; } = [];

}