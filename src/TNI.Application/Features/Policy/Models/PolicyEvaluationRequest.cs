namespace TNI.Application.Features.Policy.Models;

public sealed record PolicyEvaluationRequest

{

    // Employee eligibility

    public string EmployeeCountry { get; init; } = string.Empty;

    public EmploymentRegion EmploymentRegion { get; init; }

    public bool IsPermanentEmployee { get; init; }

    // Certification or training completion

    public bool IsSuccessfullyCompleted { get; init; }

    public DateTime? CompletionDate { get; init; }

    // Claim submission

    public DateTime? ClaimSubmissionDate { get; init; }

    // Required claim evidence

    public bool HasCertificateOrMarksheet { get; init; }

    public bool HasInvoiceReceiptOrPaymentProof { get; init; }

    public bool HasApprovedLAndDEmail { get; init; }

    // Sponsorship cost, including taxes

    public decimal? TotalTrainingCostIncludingTaxes { get; init; }

    // Group training details

    public bool IsGroupTraining { get; init; }

    public int? ParticipantCount { get; init; }

}
