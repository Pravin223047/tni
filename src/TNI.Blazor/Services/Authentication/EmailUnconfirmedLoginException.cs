namespace TNI.Blazor.Services.Authentication;

/// <summary>
/// Indicates that the supplied password was correct but the account email is not yet verified.
/// This state is safe to disclose to the person who just proved knowledge of the password.
/// </summary>
public sealed class EmailUnconfirmedLoginException : Exception
{
    public EmailUnconfirmedLoginException()
        : base("The email address for this account has not been confirmed.") { }
}
