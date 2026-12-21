namespace TNI.Blazor.Models.Applications;

public sealed record CreateApplicationResponse(
    string Message,
    Guid ApplicationId);
