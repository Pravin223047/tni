using TNI.Application.Features.Authentication;

namespace TNI.Application.Tests.Features.Authentication;

public sealed class LoginRecoveryLinkPolicyTests
{
    [Fact]
    public void ShouldShowResendVerification_WhenPasswordWasVerifiedAndEmailUnconfirmed_ReturnsTrue()
    {
        Assert.True(LoginRecoveryLinkPolicy.ShouldShowResendVerification(
            passwordVerifiedButEmailUnconfirmed: true));
    }

    [Fact]
    public void ShouldShowResendVerification_WhenVerificationStateIsUnknownOrNotConfirmedByPassword_ReturnsFalse()
    {
        Assert.False(LoginRecoveryLinkPolicy.ShouldShowResendVerification(
            passwordVerifiedButEmailUnconfirmed: false));
    }
}
