namespace TNI.Application.Features.DocumentIntelligence.DTOs;

public sealed record NormalizedBankTransaction

{

    public DateTime? TransactionDate { get; init; }

    public decimal? TransactionAmount { get; init; }

    public string? TransactionDirection { get; init; }

    public string? TransactionReference { get; init; }

    public string? TransactionDescription { get; init; }

    public string? Currency { get; init; }

}

public sealed record NormalizedDocumentData

{

    public string DocumentType { get; init; } = string.Empty;

    // Employee and candidate identity

    public string? EmployeeId { get; init; }

    public string? EmployeeName { get; init; }

    public string? CandidateName { get; init; }

    // Bank account information

    public string? AccountHolderName { get; init; }

    public string? BankName { get; init; }

    public string? BankAccountLast4 { get; init; }

    public DateTime? StatementPeriodStart { get; init; }

    public DateTime? StatementPeriodEnd { get; init; }

    public DateTime? StatementGeneratedAt { get; init; }

    public IReadOnlyList<NormalizedBankTransaction> BankTransactions { get; init; } = [];

    // Certification information

    public string? CertificationName { get; init; }

    public string? Provider { get; init; }

    public string? ExamCode { get; init; }

    public string? CertificateId { get; init; }

    public string? Result { get; init; }

    // Sponsorship information

    public string? ApprovalReference { get; init; }

    public string? SponsoringCompany { get; init; }

    public string? SponsorshipTerms { get; init; }

    public string? ApprovedAmountText { get; init; }

    public decimal? ApprovedAmount { get; init; }

    // Payment and transaction information

    public string? TransactionReference { get; init; }

    public string? TransactionDescription { get; init; }

    public string? TransactionDirection { get; init; }

    public string? PaymentStatus { get; init; }

    public decimal? Subtotal { get; init; }

    public decimal? TaxAmount { get; init; }

    public decimal? TransactionAmount { get; init; }

    public string? Currency { get; init; }

    // Dates

    public DateTime? ApprovalDate { get; init; }

    public DateTime? ExamDate { get; init; }

    public DateTime? IssueDate { get; init; }

    public DateTime? ExpiryDate { get; init; }

    public DateTime? TransactionDate { get; init; }

    // Verification metadata

    public double? OverallConfidence { get; init; }

    public IReadOnlyList<string> MissingFields { get; init; } = [];

    public IReadOnlyDictionary<string, string> AdditionalFields { get; init; }

        = new Dictionary<string, string>();

}
