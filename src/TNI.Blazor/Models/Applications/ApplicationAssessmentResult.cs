namespace TNI.Blazor.Models.Applications;

public sealed class ApplicationAssessmentResult
{
    public Guid ApplicationId { get; init; }
    public string ApplicationNumber { get; init; } = string.Empty;
    public string EmployeeId { get; init; } = string.Empty;
    public string CertificationName { get; init; } = string.Empty;
    public int DocumentsAnalyzed { get; init; }
    public int DocumentsMissing { get; init; }
    public bool RequiresManualReview { get; init; }
    public bool IsWithinPolicy { get; init; }
    public PolicyEvaluationResult PolicyEvaluation { get; init; } = new();
    public IReadOnlyList<AssessmentFinding> Findings { get; init; } = [];
}

public sealed class PolicyEvaluationResult
{
    public bool IsWithinPolicy { get; init; }
    public bool RequiresManualReview { get; init; }
    public decimal? IndividualCost { get; init; }
    public int? RetentionPeriodMonths { get; init; }
    public string? RetentionDecision { get; init; }
    public IReadOnlyList<AssessmentFinding> Findings { get; init; } = [];
}

public sealed class AssessmentFinding
{
    public string Code { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public string Severity { get; init; } = string.Empty;
}
