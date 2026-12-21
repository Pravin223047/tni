namespace TNI.Blazor.Models.Applications;

public sealed record CreateApplicationRequest(
    string CertificationName,
    string Provider,
    string ExamCode,
    string Category,
    DateOnly ExamDate,
    string Result,
    decimal ApprovedAmount,
    string ApprovalReference,
    DateOnly ApprovalDate,
    string? ScholarshipNotes,
    decimal OriginalExamFee,
    decimal DiscountAmount,
    decimal TaxAmount,
    decimal ActualAmountPaid,
    string? PaymentNotes);
