namespace TNI.Blazor.Models.Applications;

public sealed record MyApplicationSummary(
    Guid Id,
    string ApplicationNumber,
    string CertificationName,
    string Provider,
    string ExamCode,
    DateTime CreatedAt,
    string Status,
    decimal ApprovedAmount,
    decimal ActualAmountPaid,
    string ApprovalReference,
    string Category = "");
