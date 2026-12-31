namespace TNI.Application.Features.Applications.Queries.GetMyApplications;

public sealed record MyApplicationResponse(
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
