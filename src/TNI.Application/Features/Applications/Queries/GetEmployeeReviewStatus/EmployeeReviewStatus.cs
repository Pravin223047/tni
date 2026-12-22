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
    string ApplicationStatusLabel = "");

public sealed record EmployeeDocumentStatus(
    Guid DocumentId,
    int DocumentType,
    string FileName,
    string VerificationStatus,
    bool IsAnalyzed);
