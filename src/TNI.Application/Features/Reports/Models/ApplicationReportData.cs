namespace TNI.Application.Features.Reports.Models;

public sealed class ApplicationReportData
{
    public Guid ApplicationId { get; init; }
    public Guid AssessmentId { get; init; }
    public string ApplicationNumber { get; init; } = string.Empty;
    public string EmployeeId { get; init; } = string.Empty;
    public string EmployeeName { get; init; } = string.Empty;
    public string CertificationName { get; init; } = string.Empty;
    public string Provider { get; init; } = string.Empty;
    public string ExamCode { get; init; } = string.Empty;
    public DateTime? ExamDate { get; init; }
    public decimal? ApprovedAmount { get; init; }
    public decimal? ActualAmountPaid { get; init; }
    public DateTime AssessedAt { get; init; }
    public string PolicyVersion { get; init; } = string.Empty;
    public bool IsWithinPolicy { get; init; }
    public bool RequiresManualReview { get; init; }
    public int DocumentsAnalyzed { get; init; }
    public int DocumentsMissing { get; init; }
    public IReadOnlyList<string> Findings { get; init; } = [];
}
