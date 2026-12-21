namespace TNI.Blazor.Models.Authentication;

public sealed class ApiMessageResponse
{
    public string Message { get; set; } = string.Empty;
    public Guid? UserId { get; set; }
    public bool AlreadyVerified { get; set; }
}