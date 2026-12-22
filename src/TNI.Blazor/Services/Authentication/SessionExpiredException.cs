namespace TNI.Blazor.Services.Authentication;

/// <summary>Expected control-flow signal used when the server-side JWT session is no longer available.</summary>
public sealed class SessionExpiredException : Exception
{
    public SessionExpiredException() : base("The authenticated session is no longer available.") { }
}
