using TNI.Domain.Enums;
using System.Collections.Generic;

namespace TNI.Domain.Entities;

public class TniApplication
{
    // Primary key
    public Guid Id { get; private set; }
    // Employee information
    public Guid EmployeeUserId { get; private set; }
    public string EmployeeId { get; private set; } = string.Empty;
    // Application information
    public string ApplicationNumber { get; private set; } = string.Empty;
    public Guid? IdempotencyKey { get; private set; }
    public string? RequestFingerprint { get; private set; }
    public TniApplicationStatus Status { get; private set; }
    // Certification information
    public string CertificationName { get; private set; } = string.Empty;
    public string Provider { get; private set; } = string.Empty;
    public string ExamCode { get; private set; } = string.Empty;
    public string Category { get; private set; } = string.Empty;
    public DateTime ExamDate { get; private set; }
    public string Result { get; private set; } = string.Empty;
    // Sponsorship approval information
    public decimal ApprovedAmount { get; private set; }
    public string ApprovalReference { get; private set; } = string.Empty;
    public DateTime ApprovalDate { get; private set; }
    public string? SponsorshipNotes { get; private set; }
    // Payment information
    public decimal OriginalExamFee { get; private set; }
    public decimal DiscountAmount { get; private set; }
    public decimal TaxAmount { get; private set; }
    public decimal ActualAmountPaid { get; private set; }
    public string? PaymentNotes { get; private set; }
    // Review information
    public string? ReviewerComments { get; private set; }
    /// <summary>Final reimbursement amount authorized by HR; distinct from sponsorship ApprovedAmount.</summary>
    public decimal? HrApprovedAmount { get; private set; }
    public ClaimRejectionDisposition? RejectionDisposition { get; private set; }
    public Guid? ReviewedBy { get; private set; }
    public DateTime? ReviewedAt { get; private set; }
    public byte[] RowVersion { get; private set; } = Array.Empty<byte>();
    // Audit information
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }
    //Application documents navigation property
    public ICollection<TniApplicationDocument> Documents { get; private set; } = new List<TniApplicationDocument>();
    // Required by Entity Framework Core
    private TniApplication()
    {
    }

    // Factory method
    public static TniApplication Create(

        Guid employeeUserId,

        string employeeId,

        string applicationNumber,

        string certificationName,

        string provider,

        string examCode,

        string category,

        DateTime examDate,

        string result,

        decimal approvedAmount,

        string approvalReference,

        DateTime approvalDate,

        string? sponsorshipNotes,

        decimal originalExamFee,

        decimal discountAmount,

        decimal taxAmount,

        decimal actualAmountPaid,

        string? paymentNotes,
        Guid? idempotencyKey = null,
        string? requestFingerprint = null)

    {
        // Employee validation
        if (employeeUserId == Guid.Empty)
            throw new ArgumentException(
                "A valid employee user ID is required.",
                nameof(employeeUserId));
        Required(employeeId, nameof(employeeId));
        Required(applicationNumber, nameof(applicationNumber));

        // Certification validation
        Required(certificationName, nameof(certificationName));
        Required(provider, nameof(provider));
        Required(examCode, nameof(examCode));
        Required(category, nameof(category));
        Required(result, nameof(result));

        // Sponsorship validation
        if (approvedAmount <= 0)
            throw new ArgumentOutOfRangeException(
                nameof(approvedAmount),
                "Approved sponsorship amount must be greater than zero.");
        Required(approvalReference, nameof(approvalReference));
        if (approvalDate == default)
            throw new ArgumentException(
                "A valid approval date is required.",
                nameof(approvalDate));

        // Payment validation
        if (originalExamFee <= 0)
            throw new ArgumentOutOfRangeException(
                nameof(originalExamFee),
                "Original examination fee must be greater than zero.");
        if (discountAmount < 0 || discountAmount > originalExamFee)
            throw new ArgumentOutOfRangeException(
                nameof(discountAmount),
                "Discount must be between zero and the original examination fee.");

        if (taxAmount < 0)
            throw new ArgumentOutOfRangeException(
                nameof(taxAmount),
                "Tax amount cannot be negative.");

        if (actualAmountPaid <= 0)
            throw new ArgumentOutOfRangeException(
                nameof(actualAmountPaid),
                "Actual amount paid must be greater than zero.");

        if (actualAmountPaid > approvedAmount)
            throw new ArgumentOutOfRangeException(
                nameof(actualAmountPaid),
                "Actual amount paid cannot exceed the approved sponsorship amount.");

        // Date validation
        if (examDate == default)
            throw new ArgumentException(
                "A valid examination date is required.",
                nameof(examDate));
        var now = DateTime.UtcNow;
        return new TniApplication
        {
            Id = Guid.NewGuid(),
            EmployeeUserId = employeeUserId,
            EmployeeId = employeeId.Trim(),
            ApplicationNumber = applicationNumber.Trim(),
            IdempotencyKey = idempotencyKey,
            RequestFingerprint = requestFingerprint,
            Status = TniApplicationStatus.Submitted,
            CertificationName = certificationName.Trim(),
            Provider = provider.Trim(),
            ExamCode = examCode.Trim(),
            Category = category.Trim(),
            ExamDate = examDate,
            Result = result.Trim(),
            ApprovedAmount = approvedAmount,
            ApprovalReference = approvalReference.Trim(),
            ApprovalDate = approvalDate,
            SponsorshipNotes = NormalizeOptional(sponsorshipNotes),
            OriginalExamFee = originalExamFee,
            DiscountAmount = discountAmount,
            TaxAmount = taxAmount,
            ActualAmountPaid = actualAmountPaid,
            PaymentNotes = NormalizeOptional(paymentNotes),
            CreatedAt = now,
            UpdatedAt = now
        };

    }

    // Move submitted application into review

    public void StartReview()

    {

        if (Status != TniApplicationStatus.Submitted)

            throw new InvalidOperationException(

                "Only submitted applications can enter review.");

        Status = TniApplicationStatus.UnderReview;

        UpdatedAt = DateTime.UtcNow;

    }

    /// <summary>
    /// Records that automated document verification could not establish a verified result.
    /// This is not an HR decision and does not request action from the employee.
    /// </summary>
    public void RequireDocumentReview()
    {
        if (Status != TniApplicationStatus.Submitted)
            throw new InvalidOperationException("Only submitted applications can require document review.");
        Status = TniApplicationStatus.DocumentReviewRequired;
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>
    /// Completes manual/reprocessed document verification and moves the claim into HR review.
    /// </summary>
    public void CompleteDocumentReview()
    {
        if (Status != TniApplicationStatus.DocumentReviewRequired)
            throw new InvalidOperationException("Only applications requiring document review can enter HR review.");
        Status = TniApplicationStatus.UnderReview;
        UpdatedAt = DateTime.UtcNow;
    }

    public void ReopenForDocumentProcessing()
    {
        if (Status is TniApplicationStatus.Approved or TniApplicationStatus.Rejected)
            throw new InvalidOperationException("Completed applications cannot be reopened for document processing.");
        Status = TniApplicationStatus.Submitted;
        ReviewerComments = null;
        ReviewedBy = null;
        ReviewedAt = null;
        UpdatedAt = DateTime.UtcNow;
    }

    // Request additional information from employee

    public void RequestInformation(

        Guid reviewerId,

        string comments)

    {

        EnsureReviewer(reviewerId);

        if (Status != TniApplicationStatus.UnderReview)

            throw new InvalidOperationException(

                "Only applications under review can request information.");

        Required(comments, nameof(comments));

        Status = TniApplicationStatus.InformationRequested;

        ReviewerComments = comments.Trim();

        ReviewedBy = reviewerId;

        ReviewedAt = DateTime.UtcNow;

        UpdatedAt = DateTime.UtcNow;

    }

    // Employee resubmits requested information

    public void Resubmit()

    {

        if (Status != TniApplicationStatus.InformationRequested)

            throw new InvalidOperationException(

                "Only applications awaiting information can be resubmitted.");

        Status = TniApplicationStatus.Submitted;

        ReviewerComments = null;

        RejectionDisposition = null;

        ReviewedBy = null;

        ReviewedAt = null;

        UpdatedAt = DateTime.UtcNow;

    }

    // Approve a claim with an explicit HR-authorized reimbursement amount.
    public void Approve(Guid reviewerId, decimal approvedReimbursementAmount, string? comments = null)
    {
        EnsureReviewer(reviewerId);
        if (Status != TniApplicationStatus.UnderReview)
            throw new InvalidOperationException("Only applications under review can be approved.");
        var roundedAmount = decimal.Round(approvedReimbursementAmount, 2, MidpointRounding.AwayFromZero);
        var payableCap = Math.Min(ActualAmountPaid, ApprovedAmount);
        if (roundedAmount <= 0 || roundedAmount > payableCap)
            throw new ArgumentOutOfRangeException(nameof(approvedReimbursementAmount),
                "HR-approved reimbursement must be at least 0.01 and cannot exceed the sponsorship approved amount or amount paid.");
        HrApprovedAmount = roundedAmount;
        RejectionDisposition = null;
        Status = TniApplicationStatus.Approved;
        ReviewerComments = NormalizeOptional(comments);
        ReviewedBy = reviewerId;
        ReviewedAt = DateTime.UtcNow;
        UpdatedAt = DateTime.UtcNow;
    }

    // Reject with an explicit, auditable resubmission disposition.
    public void Reject(Guid reviewerId, string comments) =>
        Reject(reviewerId, comments, ClaimRejectionDisposition.Closed);

    public void Reject(Guid reviewerId, string comments, ClaimRejectionDisposition disposition)
    {
        EnsureReviewer(reviewerId);
        Required(comments, nameof(comments));
        if (!Enum.IsDefined(disposition))
            throw new ArgumentOutOfRangeException(nameof(disposition));
        if (Status != TniApplicationStatus.UnderReview)
            throw new InvalidOperationException("Only applications under review can be rejected.");
        RejectionDisposition = disposition;
        Status = disposition == ClaimRejectionDisposition.Resubmittable
            ? TniApplicationStatus.InformationRequested
            : TniApplicationStatus.Rejected;
        ReviewerComments = comments.Trim();
        ReviewedBy = reviewerId;
        ReviewedAt = DateTime.UtcNow;
        UpdatedAt = DateTime.UtcNow;
    }

    // Ensure reviewer identity is valid

    private static void EnsureReviewer(Guid reviewerId)

    {

        if (reviewerId == Guid.Empty)

            throw new ArgumentException(

                "A valid reviewer ID is required.",

                nameof(reviewerId));

    }

    // Validate required strings

    private static void Required(string? value, string parameterName)

    {

        if (string.IsNullOrWhiteSpace(value))

            throw new ArgumentException(

                $"{parameterName} is required.",

                parameterName);

    }

    // Normalize optional strings

    private static string? NormalizeOptional(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

}
 