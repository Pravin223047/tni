namespace TNI.Blazor.Models.Applications;

public sealed class EmployeeReviewStatus
{
    public Guid ApplicationId { get; set; }
    public string SubmissionStatus { get; set; } = "Unknown";
    public List<EmployeeDocumentStatus> Documents { get; set; } = [];
    public ApplicationAssessmentResult? Assessment { get; set; }
    public string ReportGenerationStatus { get; set; } = "NotStarted";
    public string DispatchStatus { get; set; } = "NotQueued";
    public string EmployeeEmailStatus { get; set; } = "Pending";
    public DateTimeOffset? EmployeeEmailSentAtUtc { get; set; }
    public string HrEmailStatus { get; set; } = "Pending";
    public DateTimeOffset? HrEmailSentAtUtc { get; set; }
    public bool DispatchWorkerEnabled { get; set; }
    public string? TraceId { get; set; }
}

public sealed class EmployeeDocumentStatus
{
    public Guid DocumentId { get; set; }
    public int DocumentType { get; set; }
    public string FileName { get; set; } = string.Empty;
    public string VerificationStatus { get; set; } = string.Empty;
    public bool IsAnalyzed { get; set; }
}
