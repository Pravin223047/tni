using System.ComponentModel.DataAnnotations;

namespace TNI.API.Contracts.Authentication;

public sealed record ForgotPasswordRequest(
    [param: Required, EmailAddress, StringLength(256)] string Email);
