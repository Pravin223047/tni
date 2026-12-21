using System.Text.Json.Serialization;

using MediatR;

namespace TNI.Application.Features.CreateApplication.Commands;

public sealed record CreateApplicationCommand(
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
    Guid? IdempotencyKey = null
) : IRequest<Guid>;
 