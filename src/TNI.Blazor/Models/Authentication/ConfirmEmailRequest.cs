namespace TNI.Blazor.Models.Authentication;

public sealed class ConfirmEmailRequest
{
    public Guid UserId { get; set; }
    public string Token { get; set; } = string.Empty;
}