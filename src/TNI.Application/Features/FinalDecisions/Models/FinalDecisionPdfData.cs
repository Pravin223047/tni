namespace TNI.Application.Features.FinalDecisions.Models;

public sealed class FinalDecisionPdfData
{
    public string DecisionType { get; init; } = string.Empty;
    public string DecisionStatus { get; init; } = string.Empty;
    public string? RejectionDisposition { get; init; }
    public string ApplicationNumber { get; init; } = string.Empty;
    public string EmployeeId { get; init; } = string.Empty;
    public string EmployeeName { get; init; } = string.Empty;
    public string EmployeeEmail { get; init; } = string.Empty;
    public string CertificationName { get; init; } = string.Empty;
    public string Provider { get; init; } = string.Empty;
    public string ExamCode { get; init; } = string.Empty;
    public string Category { get; init; } = string.Empty;
    public DateTime ExamDate { get; init; }
    public string Result { get; init; } = string.Empty;
    public decimal SponsorshipApprovedAmount { get; init; }
    public string ApprovalReference { get; init; } = string.Empty;
    public DateTime ApprovalDate { get; init; }
    public decimal OriginalExamFee { get; init; }
    public decimal DiscountAmount { get; init; }
    public decimal TaxAmount { get; init; }
    public decimal ActualAmountPaid { get; init; }
    public decimal? HrApprovedAmount { get; init; }
    public string? ReviewerComments { get; init; }
    public DateTime? ReviewedAt { get; init; }
    public DateTime ApplicationCreatedAt { get; init; }
    public IReadOnlyList<FinalDecisionTimelineItem> Timeline { get; init; } = [];
    /// <summary>Admin approval signature; populated only for Approve.</summary>
    public byte[]? SignatureBytes { get; init; }
}

public sealed record FinalDecisionTimelineItem(
    string EventType,
    string? FromStatus,
    string? ToStatus,
    string? Remarks,
    DateTime OccurredAtUtc);
