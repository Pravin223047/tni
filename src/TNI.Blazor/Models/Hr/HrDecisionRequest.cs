namespace TNI.Blazor.Models.Hr;

public sealed record HrDecisionRequest(
    decimal? HrApprovedAmount,
    string? Remarks,
    string? Reason,
    string? Disposition,
    string ExpectedRowVersion);

public sealed record HrDecisionResponse
{
    public Guid ApplicationId { get; init; }
    public string Status { get; init; } = string.Empty;
    public decimal? HrApprovedAmount { get; init; }
    public string? ReviewerComments { get; init; }
}

public sealed record HrDocumentActionResponse
{
    public Guid DocumentId { get; init; }
    public string Status { get; init; } = string.Empty;
    public string? Notes { get; init; }
}
