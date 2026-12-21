using System.Text.Json.Serialization;

namespace TNI.Application.Features.Applications.Queries.GetApplicationDetails;

public sealed record ApplicationDetailsResponse(

    Guid Id,

    string ApplicationNumber,

    string Status,

    // Certification details

    string CertificationName,

    string Provider,

    string ExamCode,

    string Category,

    DateTime ExamDate,

    string Result,

    // Sponsorship details

    decimal ApprovedAmount,

    string ApprovalReference,

    DateTime ApprovalDate,

    [property: JsonPropertyName("scholarshipNotes")] string? SponsorshipNotes,

    // Payment details

    decimal OriginalExamFee,

    decimal DiscountAmount,

    decimal TaxAmount,

    decimal ActualAmountPaid,

    string? PaymentNotes,

    // Review details

    string? ReviewerComments,

    DateTime CreatedAt,

    DateTime UpdatedAt

);
 