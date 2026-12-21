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
    string? ScholarshipNotes,
    decimal OriginalExamFee,
    decimal DiscountAmount,
    decimal TaxAmount,
    decimal ActualAmountPaid,
    string? PaymentNotes
) : IRequest<Guid>;
 