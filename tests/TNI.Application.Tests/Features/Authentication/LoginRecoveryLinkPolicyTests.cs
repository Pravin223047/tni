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
    public void ShouldHideResendVerification_WhenVerificationStateIsUnknown_ReturnsFalse()
    {
        Assert.False(LoginRecoveryLinkPolicy.ShouldShowResendVerification(
            passwordVerifiedButEmailUnconfirmed: false));
    }
}
