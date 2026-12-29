namespace TNI.Blazor.Models.Hr;

public sealed record HrClaimDetailsResponse
{
    public HrClaimDetailsApplication Application { get; init; } = new();
    public IReadOnlyList<HrClaimDocument> Documents { get; init; } = Array.Empty<HrClaimDocument>();
    public HrClaimAssessment? Assessment { get; init; }
    public IReadOnlyList<HrClaimTimelineEvent> Timeline { get; init; } = Array.Empty<HrClaimTimelineEvent>();
    public IReadOnlyList<HrClaimReport> Reports { get; init; } = Array.Empty<HrClaimReport>();
    public HrMailDispatchDebug? MailDispatch { get; init; }
    public HrFinanceMailStatus? FinanceMail { get; init; }
    public IReadOnlyList<string> FindingOverrides { get; init; } = Array.Empty<string>();
}

public sealed record HrMailDispatchDebug
{
    public string Status { get; init; } = string.Empty;
    public int AttemptCount { get; init; }
    public DateTime? NextAttemptAtUtc { get; init; }
    public string? LastErrorCode { get; init; }
    public DateTime? UpdatedAtUtc { get; init; }
    public bool WorkerEnabled { get; init; }
    public string? Diagnostic { get; init; }
}

public sealed record HrFinanceMailStatus
{
    public string Status { get; init; } = string.Empty;
    public string? DecisionType { get; init; }
    public int AttemptCount { get; init; }
    public DateTime? SentAtUtc { get; init; }
    public string? LastErrorCode { get; init; }
    public DateTime? NextAttemptAtUtc { get; init; }
    public string? Diagnostic { get; init; }
}
public sealed record HrClaimDetailsApplication
{
    public Guid Id { get; init; }
    public string ApplicationNumber { get; init; } = string.Empty;
    public string Status { get; init; } = string.Empty;
    public string StatusLabel { get; init; } = string.Empty;
    public string EmployeeId { get; init; } = string.Empty;
    public string FullName { get; init; } = string.Empty;
    public string? Email { get; init; }
    public string CertificationName { get; init; } = string.Empty;
    public string? Provider { get; init; }
    public string? ExamCode { get; init; }
    public DateTime? ExamDate { get; init; }
    public string? Result { get; init; }
    public decimal? ApprovedAmount { get; init; }
    public string? ApprovalReference { get; init; }
    public DateTime? ApprovalDate { get; init; }
    public decimal? OriginalExamFee { get; init; }
    public decimal? DiscountAmount { get; init; }
    public decimal? TaxAmount { get; init; }
    public decimal ActualAmountPaid { get; init; }
    public decimal? HrApprovedAmount { get; init; }
    public string? ReviewerComments { get; init; }
    public DateTime CreatedAt { get; init; }
    public DateTime? ReviewedAt { get; init; }
    public string RowVersion { get; init; } = string.Empty;
    public bool CanCurrentUserDecide { get; init; }
}

public sealed record HrClaimDocument
{
    public Guid Id { get; init; }
    public string DocumentType { get; init; } = string.Empty;
    public string OriginalFileName { get; init; } = string.Empty;
    public string ContentType { get; init; } = string.Empty;
    public long FileSizeBytes { get; init; }
    public string VerificationStatus { get; init; } = string.Empty;
    public string? VerificationNotes { get; init; }
    public bool IsCurrent { get; init; }
    public bool IsPendingReplacement { get; init; }
    public int VersionNumber { get; init; }
    public bool IsAnalyzed { get; init; }
    public int VerificationPercent { get; init; }
    public int AnalysisPercent { get; init; }
    public int OverallPercent { get; init; }
    public int RemainingPercent { get; init; }
    public string ProgressStage { get; init; } = string.Empty;
    public DateTime? ReplacementUnlockedAtUtc { get; init; }
    public string? ReplacementUnlockReason { get; init; }
}

public sealed record HrClaimAssessment
{
    public string AssessmentJson { get; init; } = string.Empty;
    public string? PolicyVersion { get; init; }
    public DateTime AssessedAt { get; init; }
}

public sealed record HrClaimTimelineEvent
{
    public string EventType { get; init; } = string.Empty;
    public string? FromStatus { get; init; }
    public string? ToStatus { get; init; }
    public string? ActorRole { get; init; }
    public string? Remarks { get; init; }
    public DateTime OccurredAtUtc { get; init; }
}

public sealed record HrAssessmentRecoveryResponse
{
    public Guid ApplicationId { get; init; }
    public string Status { get; init; } = string.Empty;
    public string? CorrelationId { get; init; }
}

public sealed record HrClaimReport
{
    public Guid Id { get; init; }
    public string ReportType { get; init; } = string.Empty;
    public long FileSizeBytes { get; init; }
    public DateTime GeneratedAt { get; init; }
    public IReadOnlyList<string> EmailStatuses { get; init; } = Array.Empty<string>();
}
