using TNI.Domain.Entities;

using TNI.Domain.Enums;

using Xunit;

namespace TNI.Domain.Tests.Entities;

public class TniApplicationTests

{

    private static readonly Guid EmployeeUserId =

        Guid.NewGuid();

    private static readonly Guid ReviewerId =

        Guid.NewGuid();

    private static TniApplication CreateValidApplication()

    {

        return TniApplication.Create(

            employeeUserId: EmployeeUserId,

            employeeId: "YASH1001",

            applicationNumber: "TNI-2026-0001",

            certificationName: "AZ-204",

            provider: "Microsoft",

            examCode: "AZ-204",

            category: "Cloud Certification",

            examDate: new DateTime(2026, 12, 15),

            result: "Passed",

            approvedAmount: 20000m,

            approvalReference: "SCH-2026-001",

            approvalDate: new DateTime(2026, 11, 1),

            sponsorshipNotes: "Approved scholarship",

            originalExamFee: 20000m,

            discountAmount: 5000m,

            taxAmount: 2700m,

            actualAmountPaid: 17700m,

            paymentNotes: "Discount applied"

        );

    }

    // -----------------------------------------

    // Application Creation Tests

    // -----------------------------------------

    [Fact]
    public void Create_WithIdempotencyMetadata_PersistsKeyAndFingerprint()
    {
        var key = Guid.NewGuid();
        var fingerprint = new string('A', 64);
        var application = TniApplication.Create(
            EmployeeUserId, "YASH1001", "TNI-2026-IDEMPOTENT", "AZ-204", "Microsoft", "AZ-204",
            "Cloud Certification", new DateTime(2026, 12, 15), "Passed", 20000m, "SCH-2026-001",
            new DateTime(2026, 11, 1), "Sponsorship", 20000m, 0m, 0m, 20000m, null, key, fingerprint);
        Assert.Equal(key, application.IdempotencyKey);
        Assert.Equal(fingerprint, application.RequestFingerprint);
    }

    [Fact]
    public void Create_RejectsActualAmountPaidAboveApprovedSponsorshipAmount()
    {
        var exception = Assert.Throws<ArgumentOutOfRangeException>(() =>
            TniApplication.Create(
                employeeUserId: EmployeeUserId,
                employeeId: "YASH1001",
                applicationNumber: "TNI-2026-OVER-APPROVED",
                certificationName: "AZ-204",
                provider: "Microsoft",
                examCode: "AZ-204",
                category: "Cloud Certification",
                examDate: new DateTime(2026, 12, 15),
                result: "Passed",
                approvedAmount: 5471m,
                approvalReference: "SCH-2026-001",
                approvalDate: new DateTime(2026, 11, 1),
                sponsorshipNotes: null,
                originalExamFee: 4865m,
                discountAmount: 2432.50m,
                taxAmount: 437.85m,
                actualAmountPaid: 5741m,
                paymentNotes: null));

        Assert.Equal("actualAmountPaid", exception.ParamName);
        Assert.StartsWith(
            "Actual amount paid cannot exceed the approved sponsorship amount.",
            exception.Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public void Create_AcceptsActualAmountPaidEqualToApprovedSponsorshipAmount()
    {
        var application = TniApplication.Create(
            employeeUserId: EmployeeUserId,
            employeeId: "YASH1001",
            applicationNumber: "TNI-2026-EQUAL-APPROVED",
            certificationName: "AZ-204",
            provider: "Microsoft",
            examCode: "AZ-204",
            category: "Cloud Certification",
            examDate: new DateTime(2026, 12, 15),
            result: "Passed",
            approvedAmount: 5471m,
            approvalReference: "SCH-2026-001",
            approvalDate: new DateTime(2026, 11, 1),
            sponsorshipNotes: null,
            originalExamFee: 5471m,
            discountAmount: 0m,
            taxAmount: 0m,
            actualAmountPaid: 5471m,
            paymentNotes: null);

        Assert.Equal(5471m, application.ApprovedAmount);
        Assert.Equal(5471m, application.ActualAmountPaid);
    }

    [Fact]
    public void Create_WithoutIdempotencyMetadata_RemainsBackwardCompatible()
    {
        var application = CreateValidApplication();
        Assert.Null(application.IdempotencyKey);
        Assert.Null(application.RequestFingerprint);
    }

    [Fact]
    public void Create_WithValidData_ShouldCreateApplication()

    {

        // Act

        var application = CreateValidApplication();

        // Assert

        Assert.NotEqual(Guid.Empty, application.Id);

        Assert.Equal(EmployeeUserId, application.EmployeeUserId);

        Assert.Equal("YASH1001", application.EmployeeId);

        Assert.Equal("TNI-2026-0001", application.ApplicationNumber);

        Assert.Equal("AZ-204", application.CertificationName);

        Assert.Equal("Microsoft", application.Provider);

        Assert.Equal(TniApplicationStatus.Submitted, application.Status);

        Assert.Equal(20000m, application.ApprovedAmount);

        Assert.Equal(17700m, application.ActualAmountPaid);

    }

    [Fact]

    public void Create_WithEmptyEmployeeUserId_ShouldThrowException()

    {

        Assert.Throws<ArgumentException>(() =>

            TniApplication.Create(

                Guid.Empty,

                "YASH1001",

                "TNI-2026-0001",

                "AZ-204",

                "Microsoft",

                "AZ-204",

                "Cloud Certification",

                new DateTime(2026, 12, 15),

                "Passed",

                20000m,

                "SCH-2026-001",

                new DateTime(2026, 11, 1),

                null,

                20000m,

                5000m,

                2700m,

                17700m,

                null

            ));

    }

    [Fact]

    public void Create_WithEmptyEmployeeId_ShouldThrowException()

    {

        Assert.Throws<ArgumentException>(() =>

            TniApplication.Create(

                EmployeeUserId,

                "",

                "TNI-2026-0001",

                "AZ-204",

                "Microsoft",

                "AZ-204",

                "Cloud Certification",

                new DateTime(2026, 12, 15),

                "Passed",

                20000m,

                "SCH-2026-001",

                new DateTime(2026, 11, 1),

                null,

                20000m,

                5000m,

                2700m,

                17700m,

                null

            ));

    }

    [Fact]

    public void Create_WithZeroApprovedAmount_ShouldThrowException()

    {

        Assert.Throws<ArgumentOutOfRangeException>(() =>

            TniApplication.Create(

                EmployeeUserId,

                "YASH1001",

                "TNI-2026-0001",

                "AZ-204",

                "Microsoft",

                "AZ-204",

                "Cloud Certification",

                new DateTime(2026, 12, 15),

                "Passed",

                0m,

                "SCH-2026-001",

                new DateTime(2026, 11, 1),

                null,

                20000m,

                5000m,

                2700m,

                17700m,

                null

            ));

    }

    [Fact]

    public void Create_WithDiscountGreaterThanOriginalFee_ShouldThrowException()

    {

        Assert.Throws<ArgumentOutOfRangeException>(() =>

            TniApplication.Create(

                EmployeeUserId,

                "YASH1001",

                "TNI-2026-0001",

                "AZ-204",

                "Microsoft",

                "AZ-204",

                "Cloud Certification",

                new DateTime(2026, 12, 15),

                "Passed",

                20000m,

                "SCH-2026-001",

                new DateTime(2026, 11, 1),

                null,

                20000m,

                25000m,

                2700m,

                17700m,

                null

            ));

    }

    [Fact]

    public void Create_WithNegativeTax_ShouldThrowException()

    {

        Assert.Throws<ArgumentOutOfRangeException>(() =>

            TniApplication.Create(

                EmployeeUserId,

                "YASH1001",

                "TNI-2026-0001",

                "AZ-204",

                "Microsoft",

                "AZ-204",

                "Cloud Certification",

                new DateTime(2026, 12, 15),

                "Passed",

                20000m,

                "SCH-2026-001",

                new DateTime(2026, 11, 1),

                null,

                20000m,

                5000m,

                -100m,

                17700m,

                null

            ));

    }

    [Fact]

    public void Create_WithZeroActualAmountPaid_ShouldThrowException()

    {

        Assert.Throws<ArgumentOutOfRangeException>(() =>

            TniApplication.Create(

                EmployeeUserId,

                "YASH1001",

                "TNI-2026-0001",

                "AZ-204",

                "Microsoft",

                "AZ-204",

                "Cloud Certification",

                new DateTime(2026, 12, 15),

                "Passed",

                20000m,

                "SCH-2026-001",

                new DateTime(2026, 11, 1),

                null,

                20000m,

                5000m,

                2700m,

                0m,

                null

            ));

    }

    // -----------------------------------------

    // Review Workflow Tests

    // -----------------------------------------

    [Fact]

    public void StartReview_WhenSubmitted_ShouldMoveToUnderReview()

    {

        // Arrange

        var application = CreateValidApplication();

        // Act

        application.StartReview();

        // Assert

        Assert.Equal(

            TniApplicationStatus.UnderReview,

            application.Status);

    }

    [Fact]

    public void StartReview_WhenNotSubmitted_ShouldThrowException()

    {

        var application = CreateValidApplication();

        application.StartReview();

        Assert.Throws<InvalidOperationException>(() =>

            application.StartReview());

    }

    [Fact]

    public void RequestInformation_WhenUnderReview_ShouldUpdateStatusAndReviewer()

    {

        // Arrange

        var application = CreateValidApplication();

        application.StartReview();

        // Act

        application.RequestInformation(

            ReviewerId,

            "Please upload a clearer payment receipt.");

        // Assert

        Assert.Equal(

            TniApplicationStatus.InformationRequested,

            application.Status);

        Assert.Equal(

            ReviewerId,

            application.ReviewedBy);

        Assert.Equal(

            "Please upload a clearer payment receipt.",

            application.ReviewerComments);

        Assert.NotNull(application.ReviewedAt);

    }

    [Fact]

    public void RequestInformation_WithEmptyReviewerId_ShouldThrowException()

    {

        var application = CreateValidApplication();

        application.StartReview();

        Assert.Throws<ArgumentException>(() =>

            application.RequestInformation(

                Guid.Empty,

                "Please provide additional information."));

    }

    [Fact]

    public void RequestInformation_WithEmptyComments_ShouldThrowException()

    {

        var application = CreateValidApplication();

        application.StartReview();

        Assert.Throws<ArgumentException>(() =>

            application.RequestInformation(

                ReviewerId,

                " "));

    }

    [Fact]

    public void Resubmit_WhenInformationRequested_ShouldMoveToSubmitted()

    {

        // Arrange

        var application = CreateValidApplication();

        application.StartReview();

        application.RequestInformation(

            ReviewerId,

            "Please provide additional documents.");

        // Act

        application.Resubmit();

        // Assert

        Assert.Equal(

            TniApplicationStatus.Submitted,

            application.Status);

        Assert.Null(application.ReviewerComments);

        Assert.Null(application.ReviewedBy);

        Assert.Null(application.ReviewedAt);

    }

    [Fact]

    public void Resubmit_WhenNotInformationRequested_ShouldThrowException()

    {

        var application = CreateValidApplication();

        Assert.Throws<InvalidOperationException>(() =>

            application.Resubmit());

    }

    // -----------------------------------------

    // Approval Tests

    // -----------------------------------------

    [Fact]

    public void Approve_WhenUnderReview_ShouldApproveApplication()

    {

        // Arrange

        var application = CreateValidApplication();

        application.StartReview();

        // Act

        application.Approve(ReviewerId, 17700m, "All documents verified successfully.");

        // Assert

        Assert.Equal(

            TniApplicationStatus.Approved,

            application.Status);

        Assert.Equal(ReviewerId, application.ReviewedBy);

        Assert.Equal(

            "All documents verified successfully.",

            application.ReviewerComments);

        Assert.NotNull(application.ReviewedAt);

    }

    [Fact]

    public void Approve_WhenNotUnderReview_ShouldThrowException()

    {

        var application = CreateValidApplication();

        Assert.Throws<InvalidOperationException>(() =>

            application.Approve(ReviewerId, 17700m));

    }

    [Fact]

    public void Approve_WithEmptyReviewerId_ShouldThrowException()

    {

        var application = CreateValidApplication();

        application.StartReview();

        Assert.Throws<ArgumentException>(() =>

            application.Approve(Guid.Empty, 17700m));

    }

    // -----------------------------------------

    // Rejection Tests

    // -----------------------------------------

    [Fact]

    public void Reject_WhenUnderReview_ShouldRejectApplication()

    {

        // Arrange

        var application = CreateValidApplication();

        application.StartReview();

        // Act

        application.Reject(

            ReviewerId,

            "Payment receipt does not match the bank statement.");

        // Assert

        Assert.Equal(

            TniApplicationStatus.Rejected,

            application.Status);

        Assert.Equal(ReviewerId, application.ReviewedBy);

        Assert.Equal(

            "Payment receipt does not match the bank statement.",

            application.ReviewerComments);

        Assert.NotNull(application.ReviewedAt);

    }

    [Fact]

    public void Reject_WithEmptyComments_ShouldThrowException()

    {

        var application = CreateValidApplication();

        application.StartReview();

        Assert.Throws<ArgumentException>(() =>

            application.Reject(ReviewerId, " "));

    }

    [Fact]

    public void Reject_WhenNotUnderReview_ShouldThrowException()

    {

        var application = CreateValidApplication();

        Assert.Throws<InvalidOperationException>(() =>

            application.Reject(

                ReviewerId,

                "Invalid application."));

    }

    // -----------------------------------------

    // Terminal State Tests

    // -----------------------------------------

    [Fact]

    public void ApprovedApplication_CannotBeRejected()

    {

        var application = CreateValidApplication();

        application.StartReview();

        application.Approve(ReviewerId, 17700m);

        Assert.Throws<InvalidOperationException>(() =>

            application.Reject(

                ReviewerId,

                "Attempt to reject approved application."));

    }

    [Fact]

    public void RejectedApplication_CannotBeApproved()

    {

        var application = CreateValidApplication();

        application.StartReview();

        application.Reject(

            ReviewerId,

            "Invalid payment evidence.");

        Assert.Throws<InvalidOperationException>(() =>

            application.Approve(ReviewerId, 17700m));

    }


    [Fact]
    public void Approve_WithValidHrAmount_PreservesSponsorshipAmount()
    {
        var application = CreateValidApplication();
        application.StartReview();
        application.Approve(ReviewerId, 15000m, "Approved for reimbursement.");
        Assert.Equal(TniApplicationStatus.Approved, application.Status);
        Assert.Equal(15000m, application.HrApprovedAmount);
        Assert.Equal(20000m, application.ApprovedAmount);
    }

    [Fact]
    public void Approve_AboveActualPaidAmount_Throws()
    {
        var application = CreateValidApplication();
        application.StartReview();
        Assert.Throws<ArgumentOutOfRangeException>(() => application.Approve(ReviewerId, 17700.01m));
    }

    [Fact]
    public void Reject_Resubmittable_RequestsInformationAndCanBeResubmitted()
    {
        var application = CreateValidApplication();
        application.StartReview();
        application.Reject(ReviewerId, "Please provide a clearer receipt.", ClaimRejectionDisposition.Resubmittable);
        Assert.Equal(TniApplicationStatus.InformationRequested, application.Status);
        Assert.Equal(ClaimRejectionDisposition.Resubmittable, application.RejectionDisposition);
        application.Resubmit();
        Assert.Equal(TniApplicationStatus.Submitted, application.Status);
        Assert.Null(application.RejectionDisposition);
    }

    [Fact]
    public void Reject_Closed_IsTerminalAndRequiresReason()
    {
        var application = CreateValidApplication();
        application.StartReview();
        Assert.Throws<ArgumentException>(() => application.Reject(ReviewerId, " ", ClaimRejectionDisposition.Closed));
        application.Reject(ReviewerId, "Claim is outside policy.", ClaimRejectionDisposition.Closed);
        Assert.Equal(TniApplicationStatus.Rejected, application.Status);
        Assert.Equal(ClaimRejectionDisposition.Closed, application.RejectionDisposition);
        Assert.Throws<InvalidOperationException>(() => application.Resubmit());
    }

    [Fact]
    public void RequireDocumentReview_WhenSubmitted_MovesToDedicatedStatus()
    {
        var application = CreateValidApplication();
        application.RequireDocumentReview();
        Assert.Equal(TniApplicationStatus.DocumentReviewRequired, application.Status);
    }

    [Fact]
    public void RequireDocumentReview_WhenNotSubmitted_Throws()
    {
        var application = CreateValidApplication();
        application.StartReview();
        Assert.Throws<InvalidOperationException>(() => application.RequireDocumentReview());
    }

    [Fact]
    public void CompleteDocumentReview_WhenRequired_MovesToUnderReview()
    {
        var application = CreateValidApplication();
        application.RequireDocumentReview();
        application.CompleteDocumentReview();
        Assert.Equal(TniApplicationStatus.UnderReview, application.Status);
    }

    [Fact]
    public void CompleteDocumentReview_WhenNotRequired_Throws()
    {
        var application = CreateValidApplication();
        Assert.Throws<InvalidOperationException>(() => application.CompleteDocumentReview());
    }

    [Fact]
    public void HrDecisionMethods_RejectDocumentReviewRequiredUntilReviewCompleted()
    {
        var application = CreateValidApplication();
        application.RequireDocumentReview();
        Assert.Throws<InvalidOperationException>(() => application.RequestInformation(ReviewerId, "Need receipt."));
        Assert.Throws<InvalidOperationException>(() => application.Approve(ReviewerId, 100m));
        Assert.Throws<InvalidOperationException>(() => application.Reject(ReviewerId, "Not eligible."));
    }

    [Fact]
    public void DocumentReviewRequired_HasHrAndEmployeeSafeLabels()
    {
        Assert.Equal("Manual document verification required", TniApplicationStatus.DocumentReviewRequired.GetHrLabel());
        var employeeLabel = TniApplicationStatus.DocumentReviewRequired.GetEmployeeLabel();
        Assert.Contains("No action is needed from you", employeeLabel);
        Assert.Contains("HR will review the document", employeeLabel);
    }

    [Fact]
    public void ClosedSearchToken_MatchesOnlyFinalDecisionStatuses()
    {
        // Admin badges read Approved — Closed / Rejected — Closed;
        // free-text "Closed" returned 0 when search matched only
        // enum names.
        Assert.True(TniApplicationStatus.Approved.MatchesSearchToken("Closed"));
        Assert.True(TniApplicationStatus.Rejected.MatchesSearchToken("closed"));
        Assert.False(TniApplicationStatus.UnderReview.MatchesSearchToken("Closed"));
        Assert.False(TniApplicationStatus.Submitted.MatchesSearchToken("Closed"));
        Assert.True(TniApplicationStatus.Approved.MatchesSearchToken("Approved"));
        Assert.True(TniApplicationStatus.UnderReview.MatchesSearchToken("review"));
        Assert.True(TniApplicationStatus.DocumentReviewRequired.MatchesSearchToken("manual"));
    }

    [Fact]
    public void SystemWorkflowEvent_PersistsActorCorrelationAndDocumentDetails()
    {
        var appId = Guid.NewGuid();
        const string correlation = "corr-3a2b-iia-001";
        const string details = "DocumentType=SponsorshipLetter;DocumentId=11111111-1111-1111-1111-111111111111";
        var workflowEvent = TniApplicationWorkflowEvent.CreateSystemProcessingEvent(
            appId, "DocumentReviewRequired", "Submitted", "DocumentReviewRequired", correlation, details);
        Assert.Equal(appId, workflowEvent.ApplicationId);
        Assert.Equal("System", workflowEvent.ActorRole);
        Assert.Null(workflowEvent.ActorUserId);
        Assert.Equal(correlation, workflowEvent.CorrelationId);
        Assert.Equal(details, workflowEvent.Remarks);
    }

}
 