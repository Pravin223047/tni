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
    public string ApplicationStatus { get; set; } = string.Empty;
    public string ApplicationStatusLabel { get; set; } = string.Empty;
    public int ProcessingPercent { get; set; }
    public string ProcessingStage { get; set; } = "Queued";
    public string? ProcessingMessage { get; set; }
    public int ProcessingAttempt { get; set; }
    public int ProcessingMaxAttempts { get; set; }
    public DateTimeOffset? NextRetryAtUtc { get; set; }
    public int DispatchAttemptCount { get; set; }
    public DateTimeOffset? DispatchNextAttemptAtUtc { get; set; }
    public string? DispatchLastErrorCode { get; set; }
    public DateTimeOffset? DispatchUpdatedAtUtc { get; set; }
    public string? MailDiagnostic { get; set; }
    public bool ShowProcessingPercent { get; set; } = true;
    public bool HrVerificationRequired { get; set; }
    public string HrVerificationEmailStatus { get; set; } = "NotRequired";
    public DateTimeOffset? HrVerificationEmailSentAtUtc { get; set; }
}

public sealed class EmployeeDocumentStatus
{
    public Guid DocumentId { get; set; }
    public int DocumentType { get; set; }
    public string FileName { get; set; } = string.Empty;
    public string VerificationStatus { get; set; } = string.Empty;
    public bool IsAnalyzed { get; set; }
    public string? Reason { get; set; }
    public bool ReplacementUnlocked { get; set; }
    public int VerificationPercent { get; set; }
    public int AnalysisPercent { get; set; }
    public int OverallPercent { get; set; }
    public int RemainingPercent { get; set; } = 100;
    public string ProgressStage { get; set; } = "Uploaded";
}

public sealed class EmployeeTimelineEvent
{
    public string EventType { get; set; } = string.Empty;
    public string? FromStatus { get; set; }
    public string? ToStatus { get; set; }
    public string? ActorRole { get; set; }
    public string? Remarks { get; set; }
    public DateTime OccurredAtUtc { get; set; }
}
