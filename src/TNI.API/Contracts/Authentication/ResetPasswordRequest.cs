using System.ComponentModel.DataAnnotations;

namespace TNI.API.Contracts.Authentication;

public sealed record ResetPasswordRequest(
    [property: Required] Guid UserId,
    [property: Required, StringLength(4096, MinimumLength = 20)] string Token,
    [property: Required, StringLength(128, MinimumLength = 8)] string NewPassword);
