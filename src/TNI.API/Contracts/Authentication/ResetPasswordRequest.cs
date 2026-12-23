using System.ComponentModel.DataAnnotations;

namespace TNI.API.Contracts.Authentication;

public sealed record ResetPasswordRequest(
    [param: Required] Guid UserId,
    [param: Required, StringLength(4096, MinimumLength = 20)] string Token,
    [param: Required, StringLength(128, MinimumLength = 8)] string NewPassword);
