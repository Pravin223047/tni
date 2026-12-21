namespace TNI.Application.Features.Assessment.Models;

public sealed record AssessmentFinding(

    string Code,

    string Category,

    string Message,

    AssessmentFindingSeverity Severity,

    Guid? DocumentId = null);
