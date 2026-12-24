using TNI.Application.Features.CreateApplication.Commands;

namespace TNI.Application.Tests.Features.CreateApplication;

public sealed class CreateApplicationCommandValidatorTests
{
    private readonly CreateApplicationCommandValidator _validator = new();

    private static CreateApplicationCommand ValidCommand(
        DateOnly? examDate = null,
        DateOnly? approvalDate = null,
        decimal approvedAmount = 1000m,
        decimal originalFee = 1000m,
        decimal discount = 100m,
        decimal tax = 18m,
        decimal actualPaid = 918m)
        => new(
            "Azure Developer Associate",
            "Microsoft",
            "AZ-204",
            "Cloud",
            examDate ?? DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-10)),
            "Passed",
            approvedAmount,
            "YASH-APP-2026-01",
            approvalDate ?? DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-20)),
            null,
            originalFee,
            discount,
            tax,
            actualPaid,
            null);

    [Fact]
    public void Validate_AcceptsConsistentAmountsAndPastDates()
    {
        var result = _validator.Validate(ValidCommand());

        Assert.True(result.IsValid);
    }

    [Fact]
    public void Validate_RejectsFutureExamDate()
    {
        var result = _validator.Validate(ValidCommand(
            examDate: DateOnly.FromDateTime(DateTime.UtcNow.AddDays(1))));

        Assert.Contains(result.Errors, error => error.PropertyName == nameof(CreateApplicationCommand.ExamDate));
    }

    [Fact]
    public void Validate_RejectsFutureApprovalDate()
    {
        var result = _validator.Validate(ValidCommand(
            approvalDate: DateOnly.FromDateTime(DateTime.UtcNow.AddDays(1))));

        Assert.Contains(result.Errors, error => error.PropertyName == nameof(CreateApplicationCommand.ApprovalDate));
    }

    [Fact]
    public void Validate_RejectsActualPaidAmountThatDoesNotMatchFeeDiscountAndTax()
    {
        var result = _validator.Validate(ValidCommand(actualPaid: 900m));

        Assert.Contains(result.Errors, error => error.PropertyName == nameof(CreateApplicationCommand.ActualAmountPaid));
    }

    [Fact]
    public void Validate_RejectsActualPaidAmountAboveApprovedSponsorshipAmount()
    {
        var result = _validator.Validate(ValidCommand(
            approvedAmount: 5471m,
            originalFee: 5741m,
            discount: 0m,
            tax: 0m,
            actualPaid: 5741m));

        Assert.Contains(result.Errors, error =>
            error.PropertyName == nameof(CreateApplicationCommand.ActualAmountPaid) &&
            error.ErrorMessage == "Actual amount paid cannot exceed the approved sponsorship amount.");
    }

    [Fact]
    public void Validate_AcceptsActualPaidAmountBelowApprovedSponsorshipAmount()
    {
        var result = _validator.Validate(ValidCommand(
            approvedAmount: 5471m,
            originalFee: 4865m,
            discount: 2432.50m,
            tax: 437.85m,
            actualPaid: 2870.35m));

        Assert.DoesNotContain(result.Errors, error =>
            error.PropertyName == nameof(CreateApplicationCommand.ActualAmountPaid) &&
            error.ErrorMessage == "Actual amount paid cannot exceed the approved sponsorship amount.");
    }

    [Fact]
    public void Validate_AcceptsActualPaidAmountEqualToApprovedSponsorshipAmount()
    {
        var result = _validator.Validate(ValidCommand(
            approvedAmount: 5471m,
            originalFee: 5471m,
            discount: 0m,
            tax: 0m,
            actualPaid: 5471m));

        Assert.DoesNotContain(result.Errors, error =>
            error.PropertyName == nameof(CreateApplicationCommand.ActualAmountPaid) &&
            error.ErrorMessage == "Actual amount paid cannot exceed the approved sponsorship amount.");
    }

    [Fact]
    public void Validate_RejectsDiscountAboveOriginalExamFee()
    {
        var result = _validator.Validate(ValidCommand(discount: 1001m));

        Assert.Contains(result.Errors, error => error.PropertyName == nameof(CreateApplicationCommand.DiscountAmount));
    }
}
