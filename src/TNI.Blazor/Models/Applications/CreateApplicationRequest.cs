using System.Text.Json.Serialization;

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
    [property: JsonPropertyName("scholarshipNotes")] string? SponsorshipNotes,
    decimal OriginalExamFee,
    decimal DiscountAmount,
    decimal TaxAmount,
    decimal ActualAmountPaid,
    string? PaymentNotes,
    Guid? IdempotencyKey = null);
