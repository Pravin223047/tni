namespace TNI.Application.Features.Reports.Models;

/// <summary>
/// Shared application and employee details used by both report audiences.
/// Assessment findings and HR-only information deliberately live in
/// audience-specific models, not in this shared model.
/// </summary>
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
}
