namespace TNI.Application.Features.Authentication;

/// <summary>
/// The resend-verification endpoint always returns a generic response and is rate limited,
/// so the recovery link can be shown without revealing whether an email belongs to an account.
/// </summary>
public static class LoginRecoveryLinkPolicy
{
    public static bool ShouldShowResendVerification(bool passwordVerifiedButEmailUnconfirmed)
        => true;
}
