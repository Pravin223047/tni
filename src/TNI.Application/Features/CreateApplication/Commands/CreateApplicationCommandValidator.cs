using FluentValidation;

namespace TNI.Application.Features.CreateApplication.Commands;

public sealed class CreateApplicationCommandValidator
    : AbstractValidator<CreateApplicationCommand>
{
    public CreateApplicationCommandValidator()
    {
        RuleFor(x => x.IdempotencyKey).Must(key => key is null || key != Guid.Empty)
            .WithMessage("A valid submission key is required.");
        RuleFor(x => x.CertificationName)
            .NotEmpty()
            .MaximumLength(200);

        RuleFor(x => x.Provider)
            .NotEmpty()
            .MaximumLength(150);

        RuleFor(x => x.ExamCode)
            .NotEmpty()
            .MaximumLength(100);

        RuleFor(x => x.Category)
            .NotEmpty()
            .MaximumLength(100);

        RuleFor(x => x.ExamDate)
            .NotEqual(default(DateOnly))
            .WithMessage("Exam date is required.")
            .LessThanOrEqualTo(DateOnly.FromDateTime(DateTime.UtcNow))
            .WithMessage("Exam date cannot be in the future.");

        RuleFor(x => x.Result)
            .NotEmpty()
            .MaximumLength(50);

        RuleFor(x => x.ApprovedAmount)
            .GreaterThan(0);

        RuleFor(x => x.ApprovalReference)
            .NotEmpty()
            .MaximumLength(100);

        RuleFor(x => x.ApprovalDate)
            .NotEqual(default(DateOnly))
            .WithMessage("Approval date is required.")
            .LessThanOrEqualTo(DateOnly.FromDateTime(DateTime.UtcNow))
            .WithMessage("Approval date cannot be in the future.");

        RuleFor(x => x.SponsorshipNotes)
            .MaximumLength(1000);

        RuleFor(x => x.OriginalExamFee)
            .GreaterThan(0);

        RuleFor(x => x.DiscountAmount)
            .GreaterThanOrEqualTo(0)
            .LessThanOrEqualTo(x => x.OriginalExamFee);

        RuleFor(x => x.TaxAmount)
            .GreaterThanOrEqualTo(0);

        RuleFor(x => x.ActualAmountPaid)
            .GreaterThan(0);

        RuleFor(x => x.ActualAmountPaid)
            .Must((command, paid) => decimal.Round(
                command.OriginalExamFee - command.DiscountAmount + command.TaxAmount,
                2,
                MidpointRounding.AwayFromZero) == decimal.Round(paid, 2, MidpointRounding.AwayFromZero))
            .WithMessage("Actual amount paid must equal original exam fee minus discount plus tax.");

        RuleFor(x => x.ActualAmountPaid)
            .LessThanOrEqualTo(x => x.ApprovedAmount)
            .WithMessage("Actual amount paid cannot exceed the approved sponsorship amount.");

        RuleFor(x => x.PaymentNotes)
            .MaximumLength(1000);

    }

}
 