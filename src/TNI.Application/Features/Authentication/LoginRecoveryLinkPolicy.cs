namespace TNI.Application.Features.Authentication;

/// <summary>
/// Shows the resend-verification action only after the user has supplied a correct
/// password and the API has confirmed that the account email is unverified.
/// Unknown users and incorrect passwords must not reveal account verification state.
/// </summary>
public static class LoginRecoveryLinkPolicy
{
    public static bool ShouldShowResendVerification(bool passwordVerifiedButEmailUnconfirmed)
        => passwordVerifiedButEmailUnconfirmed;
}
