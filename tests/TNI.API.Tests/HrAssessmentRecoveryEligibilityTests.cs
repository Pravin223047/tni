using TNI.Blazor.Models.Hr;
using TNI.Blazor.Services.Hr;

namespace TNI.API.Tests;

public sealed class HrAssessmentRecoveryEligibilityTests
{
    [Theory]
    [InlineData("submitted")]
    [InlineData("documentReviewRequired")]
    [InlineData("DocumentReviewRequired")]
    public void CanRecover_AcceptsApiCamelCaseClaimStatuses(string status)
    {
        var details = CreateDetails(status);
        Assert.True(HrAssessmentRecoveryEligibility.CanRecover(details));
    }

    [Fact]
    public void CanRecover_AcceptsApiCamelCaseDocumentEnums()
    {
        var details = CreateDetails("documentReviewRequired");
        Assert.True(HrAssessmentRecoveryEligibility.CanRecover(details));
    }

    [Fact]
    public void CanRecover_RejectsNonCurrentOrUnverifiedDocuments()
    {
        var details = CreateDetails("documentReviewRequired");
        var documents = details.Documents.ToArray();
        documents[0] = documents[0] with { IsCurrent = false };
        Assert.False(HrAssessmentRecoveryEligibility.CanRecover(details with { Documents = documents }));

        documents = details.Documents.ToArray();
        documents[1] = documents[1] with { VerificationStatus = "requiresReview" };
        Assert.False(HrAssessmentRecoveryEligibility.CanRecover(details with { Documents = documents }));

        documents = details.Documents.ToArray();
        documents[2] = documents[2] with { IsAnalyzed = false };
        Assert.False(HrAssessmentRecoveryEligibility.CanRecover(details with { Documents = documents }));
    }

    [Fact]
    public void CanRecover_RejectsExistingAssessmentOrUnsupportedStatus()
    {
        var details = CreateDetails("documentReviewRequired");
        Assert.False(HrAssessmentRecoveryEligibility.CanRecover(details with
        {
            Assessment = new HrClaimAssessment()
        }));
        Assert.False(HrAssessmentRecoveryEligibility.CanRecover(details with
        {
            Application = details.Application with { Status = "underReview" }
        }));
    }

    private static HrClaimDetailsResponse CreateDetails(string status)
    {
        var types = new[]
        {
            "sponsorshipApprovalLetter",
            "bankStatement",
            "examPaymentReceipt",
            "examCertificate"
        };
        return new HrClaimDetailsResponse
        {
            Application = new HrClaimDetailsApplication { Status = status },
            Documents = types.Select(type => new HrClaimDocument
            {
                DocumentType = type,
                VerificationStatus = "verified",
                IsCurrent = true,
                IsAnalyzed = true
            }).ToArray()
        };
    }
}
