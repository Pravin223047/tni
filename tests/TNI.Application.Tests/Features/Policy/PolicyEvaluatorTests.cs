using Microsoft.Extensions.DependencyInjection;

using TNI.Application;
using TNI.Application.Abstractions.Policy;
using TNI.Application.Features.Assessment.Services;
using TNI.Application.Features.Policy.Models;

using TNI.Application.Features.Policy.Services;

using Xunit;

namespace TNI.Application.Tests.Features.Policy;

public sealed class PolicyEvaluatorTests

{

    private readonly PolicyEvaluator _evaluator = new();

    private static PolicyEvaluationRequest CreateValidRequest()

    {

        return new PolicyEvaluationRequest

        {

            EmployeeCountry = "India",

            EmploymentRegion = EmploymentRegion.YashIndia,

            IsPermanentEmployee = true,

            IsSuccessfullyCompleted = true,

            CompletionDate = new DateTime(2026, 12, 1),

            ClaimSubmissionDate = new DateTime(2026, 12, 15),

            HasCertificateOrMarksheet = true,

            HasInvoiceReceiptOrPaymentProof = true,

            HasApprovedLAndDEmail = true,

            TotalTrainingCostIncludingTaxes = 20000m

        };

    }

    [Fact]
    public void AddApplication_RegistersPolicyEvaluator()
    {
        var services = new ServiceCollection();
        services.AddApplication();

        var registration = Assert.Single(
            services,
            service => service.ServiceType == typeof(IPolicyEvaluator));

        Assert.Equal(typeof(PolicyEvaluator), registration.ImplementationType);
        Assert.Equal(ServiceLifetime.Scoped, registration.Lifetime);
    }

    [Fact]
    public void AddApplication_RegistersApplicationAssessmentService()
    {
        var services = new ServiceCollection();
        services.AddApplication();

        var registration = Assert.Single(
            services,
            service => service.ServiceType == typeof(IApplicationAssessmentService));

        Assert.NotNull(registration.ImplementationFactory);
        Assert.Equal(ServiceLifetime.Scoped, registration.Lifetime);
    }

    [Fact]
    public void AddApplication_RegistersTrustedSystemAssessmentEntryPoint()
    {
        var services = new ServiceCollection();
        services.AddApplication();

        var registration = Assert.Single(
            services,
            service => service.ServiceType == typeof(ISystemApplicationAssessmentService));

        Assert.NotNull(registration.ImplementationFactory);
        Assert.Equal(ServiceLifetime.Scoped, registration.Lifetime);
    }

    [Fact]

    public void Evaluate_ValidIndiaPermanentEmployee_ReturnsSixMonthRetention()

    {

        var request = CreateValidRequest();

        var result = _evaluator.Evaluate(request);

        Assert.True(result.IsWithinPolicy);

        Assert.Equal(6, result.RetentionPeriodMonths);

        Assert.Equal(20000m, result.IndividualCost);

    }

    [Fact]

    public void Evaluate_ValidEuropeEmployee_DoesNotCalculateIndiaRetention()

    {

        var request = CreateValidRequest() with

        {

            EmploymentRegion = EmploymentRegion.YashEurope,

            IsPermanentEmployee = false

        };

        var result = _evaluator.Evaluate(request);

        Assert.True(result.IsWithinPolicy);

        Assert.Null(result.RetentionPeriodMonths);

        Assert.Null(result.IndividualCost);

    }

    [Fact]

    public void Evaluate_UnknownEmploymentRegion_RequiresManualReview()

    {

        var request = CreateValidRequest() with

        {

            EmploymentRegion = EmploymentRegion.Unknown

        };

        var result = _evaluator.Evaluate(request);

        Assert.False(result.IsWithinPolicy);

        Assert.True(result.RequiresManualReview);

        Assert.Contains(result.Findings,

            x => x.Code == "EMPLOYMENT_REGION_UNKNOWN");

    }

    [Fact]

    public void Evaluate_ClaimSubmittedWithin90Days_ReturnsInformationFinding()

    {

        var request = CreateValidRequest() with

        {

            CompletionDate = new DateTime(2026, 12, 1),

            ClaimSubmissionDate = new DateTime(2026, 12, 31)

        };

        var result = _evaluator.Evaluate(request);

        Assert.Contains(result.Findings,

            x => x.Code == "CLAIM_SUBMITTED_WITHIN_90_DAYS");

    }

    [Fact]

    public void Evaluate_ClaimSubmittedAfter90Days_ReturnsNonCompliance()

    {

        var request = CreateValidRequest() with

        {

            CompletionDate = new DateTime(2026, 12, 1),

            ClaimSubmissionDate = new DateTime(2027, 3, 2)

        };

        var result = _evaluator.Evaluate(request);

        Assert.False(result.IsWithinPolicy);

        Assert.Contains(result.Findings,

            x => x.Code == "CLAIM_SUBMITTED_AFTER_90_DAYS");

    }

    [Fact]

    public void Evaluate_MissingRequiredEvidence_ReturnsNonCompliance()

    {

        var request = CreateValidRequest() with

        {

            HasCertificateOrMarksheet = false,

            HasInvoiceReceiptOrPaymentProof = false,

            HasApprovedLAndDEmail = false

        };

        var result = _evaluator.Evaluate(request);

        Assert.False(result.IsWithinPolicy);

        Assert.Contains(result.Findings,

            x => x.Code == "CERTIFICATE_OR_MARKSHEET_MISSING");

        Assert.Contains(result.Findings,

            x => x.Code == "PAYMENT_EVIDENCE_MISSING");

        Assert.Contains(result.Findings,

            x => x.Code == "APPROVED_LND_EMAIL_MISSING");

    }

    [Theory]

    [InlineData(25000, 6)]

    [InlineData(25001, 12)]

    [InlineData(125000, 12)]

    [InlineData(125001, 18)]

    [InlineData(225000, 18)]

    [InlineData(225001, 24)]

    [InlineData(300000, 24)]

    public void Evaluate_IndiaTrainingCost_ReturnsCorrectRetentionPeriod(

        decimal cost,

        int expectedMonths)

    {

        var request = CreateValidRequest() with

        {

            TotalTrainingCostIncludingTaxes = cost

        };

        var result = _evaluator.Evaluate(request);

        Assert.Equal(expectedMonths, result.RetentionPeriodMonths);

    }

    [Fact]

    public void Evaluate_CostAbove300000_RequiresManagementDecision()

    {

        var request = CreateValidRequest() with

        {

            TotalTrainingCostIncludingTaxes = 350000m

        };

        var result = _evaluator.Evaluate(request);

        Assert.Null(result.RetentionPeriodMonths);

        Assert.NotNull(result.RetentionDecision);

        Assert.True(result.RequiresManualReview);

        Assert.Contains(result.Findings,

            x => x.Code == "MANAGEMENT_RETENTION_DECISION_REQUIRED");

    }

    [Fact]

    public void Evaluate_GroupTraining_CalculatesIndividualCost()

    {

        var request = CreateValidRequest() with

        {

            IsGroupTraining = true,

            TotalTrainingCostIncludingTaxes = 100000m,

            ParticipantCount = 4

        };

        var result = _evaluator.Evaluate(request);

        Assert.Equal(25000m, result.IndividualCost);

        Assert.Equal(6, result.RetentionPeriodMonths);

    }

    [Fact]

    public void Evaluate_GroupTrainingWithoutParticipantCount_RequiresReview()

    {

        var request = CreateValidRequest() with

        {

            IsGroupTraining = true,

            ParticipantCount = null

        };

        var result = _evaluator.Evaluate(request);

        Assert.Null(result.IndividualCost);

        Assert.True(result.RequiresManualReview);

        Assert.Contains(result.Findings,

            x => x.Code == "INVALID_GROUP_PARTICIPANT_COUNT");

    }

    [Fact]

    public void Evaluate_UndefinedDecimalCostBand_RequiresManualReview()

    {

        var request = CreateValidRequest() with

        {

            TotalTrainingCostIncludingTaxes = 25000.50m

        };

        var result = _evaluator.Evaluate(request);

        Assert.Null(result.RetentionPeriodMonths);

        Assert.True(result.RequiresManualReview);

        Assert.Contains(result.Findings,

            x => x.Code == "RETENTION_COST_BAND_UNDEFINED");

    }

    [Fact]

    public void Evaluate_NotSuccessfullyCompleted_DoesNotCheckClaimEvidence()

    {

        var request = CreateValidRequest() with

        {

            IsSuccessfullyCompleted = false,

            HasCertificateOrMarksheet = false,

            HasInvoiceReceiptOrPaymentProof = false,

            HasApprovedLAndDEmail = false

        };

        var result = _evaluator.Evaluate(request);

        Assert.Contains(result.Findings,

            x => x.Code == "CERTIFICATION_NOT_COMPLETED");

        Assert.DoesNotContain(result.Findings,

            x => x.Code == "CERTIFICATE_OR_MARKSHEET_MISSING");

    }

    [Fact]

    public void Evaluate_PriorApprovalTiming_IsNotReassessed()

    {

        var request = CreateValidRequest();

        var result = _evaluator.Evaluate(request);

        Assert.False(result.RequiresManualReview);

        Assert.DoesNotContain(result.Findings,

            x => x.Code == "PRIOR_APPROVAL_DATE_NOT_VERIFIED");

    }

}
