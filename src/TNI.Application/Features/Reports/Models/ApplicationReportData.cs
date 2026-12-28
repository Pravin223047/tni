
namespace TNI.Application.Features.Reports.Models;

public sealed class ApplicationReportData
{
    public Guid ApplicationId { get; init; }
    public Guid AssessmentId { get; init; }
    public string ApplicationNumber { get; init; } = string.Empty;
    public string EmployeeId { get; init; } = string.Empty;
    public string EmployeeName { get; init; } = string.Empty;
    public string? Designation { get; init; }
    public string? Location { get; init; }
    public string CertificationName { get; init; } = string.Empty;
    public string Provider { get; init; } = string.Empty;
    public string ExamCode { get; init; } = string.Empty;
    public DateTime? ExamDate { get; init; }
    public decimal? ApprovedAmount { get; init; }
    public decimal? ActualAmountPaid { get; init; }
    public string? SponsorshipReferenceNumber { get; init; }
    public DateTime? SponsorshipApprovalDate { get; init; }
    public DateTime AssessedAt { get; init; }
}
