namespace TNI.API.Contracts.Authentication;

public sealed record ConfirmEmailRequest(
    Guid UserId,
    string Token
);