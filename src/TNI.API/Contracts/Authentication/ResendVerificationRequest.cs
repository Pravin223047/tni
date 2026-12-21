using System.ComponentModel.DataAnnotations;

namespace TNI.API.Contracts.Authentication;

public sealed record ResendVerificationRequest(
    [property: Required, EmailAddress, StringLength(256)] string Email);
