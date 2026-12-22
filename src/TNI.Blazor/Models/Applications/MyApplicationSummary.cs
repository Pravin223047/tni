namespace TNI.Blazor.Models.Applications;

public sealed record MyApplicationSummary(
    Guid Id,
    string ApplicationNumber,
    string CertificationName,
    string Provider,
    DateTime CreatedAt,
    string Status,
    decimal ApprovedAmount,
    decimal ActualAmountPaid,
    string ApprovalReference);
