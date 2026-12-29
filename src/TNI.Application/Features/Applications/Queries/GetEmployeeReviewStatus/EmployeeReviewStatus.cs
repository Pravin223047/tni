using TNI.Application.Features.Assessment.Models;

namespace TNI.Application.Features.Applications.Queries.GetEmployeeReviewStatus;

public sealed record EmployeeReviewStatus(
    Guid ApplicationId,
    string SubmissionStatus,
    IReadOnlyList<EmployeeDocumentStatus> Documents,
    ApplicationAssessmentResult? Assessment,
    string ReportGenerationStatus,
    string DispatchStatus,
    string EmployeeEmailStatus,
    DateTimeOffset? EmployeeEmailSentAtUtc,
    string HrEmailStatus,
    DateTimeOffset? HrEmailSentAtUtc,
    bool DispatchWorkerEnabled,
    string? TraceId,
    string ApplicationStatus = "",
    string ApplicationStatusLabel = "",
    int ProcessingPercent = 0,
    string ProcessingStage = "Queued",
    string? ProcessingMessage = null,
    int ProcessingAttempt = 0,
    int ProcessingMaxAttempts = 0,
    DateTimeOffset? NextRetryAtUtc = null,
    int DispatchAttemptCount = 0,
    DateTimeOffset? DispatchNextAttemptAtUtc = null,
    string? DispatchLastErrorCode = null,
    DateTimeOffset? DispatchUpdatedAtUtc = null,
    string? MailDiagnostic = null,
    bool ShowProcessingPercent = true,
    bool HrVerificationRequired = false,
    string HrVerificationEmailStatus = "NotRequired",
    DateTimeOffset? HrVerificationEmailSentAtUtc = null);

public sealed record EmployeeDocumentStatus(
    Guid DocumentId,
    int DocumentType,
    string FileName,
    string VerificationStatus,
    bool IsAnalyzed,
    string? Reason = null,
    bool ReplacementUnlocked = false,
    int VerificationPercent = 0,
    int AnalysisPercent = 0,
    int OverallPercent = 0,
    int RemainingPercent = 100,
    string ProgressStage = "Uploaded");
