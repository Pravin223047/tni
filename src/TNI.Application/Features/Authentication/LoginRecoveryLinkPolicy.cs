namespace TNI.Application.Features.Authentication;

/// <summary>
/// Controls the resend-verification link using only a state reached after a successful password check.
/// It must never be inferred from an email address alone or from a generic login failure.
/// </summary>
public static class LoginRecoveryLinkPolicy
{
    public static bool ShouldShowResendVerification(bool passwordVerifiedButEmailUnconfirmed)
        => passwordVerifiedButEmailUnconfirmed;
}
