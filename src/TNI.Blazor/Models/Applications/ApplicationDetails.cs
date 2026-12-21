using System.Text.Json.Serialization;

namespace TNI.Blazor.Models.Applications;

public sealed record ApplicationDetails(
    Guid Id,
    string ApplicationNumber,
    string Status,
    string CertificationName,
    string Provider,
    string ExamCode,
    string Category,
    DateTime ExamDate,
    string Result,
    decimal ApprovedAmount,
    string ApprovalReference,
    DateTime ApprovalDate,
    [property: JsonPropertyName("scholarshipNotes")] string? SponsorshipNotes,
    decimal OriginalExamFee,
    decimal DiscountAmount,
    decimal TaxAmount,
    decimal ActualAmountPaid,
    string? PaymentNotes,
    string? ReviewerComments,
    DateTime CreatedAt,
    DateTime UpdatedAt);
