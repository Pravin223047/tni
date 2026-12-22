using TNI.Domain.Enums;

namespace TNI.Application.Abstractions.Verification;

public sealed record DocumentVerificationResult(
    DocumentVerificationStatus Status,
    string? Notes
)
{
    /// <summary>True only when automated verification positively confirms the document.</summary>
    public bool IsVerified => Status == DocumentVerificationStatus.Verified;

    /// <summary>RequiresReview, Failed and Rejected are explicitly non-success states.</summary>
    public bool IsSuccess => IsVerified;
}
 

 