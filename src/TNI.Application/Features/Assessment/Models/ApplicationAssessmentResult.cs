using TNI.Application.Features.Policy.Models;

namespace TNI.Application.Features.Assessment.Models;

public sealed class ApplicationAssessmentResult

{

    public Guid AssessmentId { get; set; }
    public Guid ApplicationId { get; init; }

    public string ApplicationNumber { get; init; } = string.Empty;

    public string EmployeeId { get; init; } = string.Empty;

    public string CertificationName { get; init; } = string.Empty;

    public int DocumentsAnalyzed { get; init; }

    public int DocumentsMissing { get; init; }

    public bool RequiresManualReview { get; init; }

    public bool IsWithinPolicy { get; init; }

    public decimal? RecommendedPayableAmount { get; init; }

    public PolicyEvaluationResult PolicyEvaluation { get; init; } = new();

    public IReadOnlyList<AssessmentFinding> Findings { get; init; } = [];

}
