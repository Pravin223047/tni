using TNI.Domain.Enums;

namespace TNI.Application.Abstractions.Verification;

public sealed record DocumentVerificationResult(
    DocumentVerificationStatus Status,
    string? Notes
);
 

 