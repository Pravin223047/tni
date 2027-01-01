namespace TNI.Blazor.Models.Hr;

public sealed record HrClaimQueueResponse
{
    public IReadOnlyList<HrClaimQueueItem> Items { get; init; } = Array.Empty<HrClaimQueueItem>();
    public int Page { get; init; }
    public int PageSize { get; init; }
    public int TotalCount { get; init; }
}

public sealed record HrClaimQueueItem
{
    public Guid ApplicationId { get; init; }
    public string ApplicationNumber { get; init; } = string.Empty;
    public string EmployeeName { get; init; } = string.Empty;
    public string EmployeeId { get; init; } = string.Empty;
    public string CertificationName { get; init; } = string.Empty;
    public string Provider { get; init; } = string.Empty;
    public string? ExamCode { get; init; }
    public string? ApprovalReference { get; init; }
    public decimal ClaimedAmount { get; init; }
    public decimal? EligibleAmount { get; init; }
    public string Status { get; init; } = string.Empty;
    public string StatusLabel { get; init; } = string.Empty;
    public DateTime SubmittedAtUtc { get; init; }
    public int DocumentCount { get; init; }
    public int RequiredDocumentCount { get; init; }
    public string AssessmentSummary { get; init; } = string.Empty;
    public string EmailStatus { get; init; } = string.Empty;
    public string RowVersion { get; init; } = string.Empty;
}
