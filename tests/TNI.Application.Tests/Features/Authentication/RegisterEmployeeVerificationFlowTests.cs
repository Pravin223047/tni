using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using TNI.Application.Abstractions.Authentication;
using TNI.Application.Abstractions.Email;
using TNI.Application.Features.Authentication.Commands.RegisterEmployee;

namespace TNI.Application.Tests.Features.Authentication;

public sealed class RegisterEmployeeVerificationFlowTests
{
    [Fact]
    public async Task Handle_RegistersEmployee_GeneratesVerificationToken_AndQueuesVerificationEmail()
    {
        var userId = Guid.NewGuid();
        var identity = new Mock<IEmployeeIdentityService>(MockBehavior.Strict);
        identity.Setup(x => x.RegisterEmployeeAsync(
                "Y12345", "Test Employee", "employee@yash.com", "Password123!", It.IsAny<CancellationToken>()))
            .ReturnsAsync(userId);
        identity.Setup(x => x.GenerateEmailConfirmationTokenAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync("token+with&symbols");

        AuthenticationEmailMessage? queued = null;
        var queue = new Mock<IAuthenticationEmailQueue>(MockBehavior.Strict);
        queue.Setup(x => x.TryEnqueue(It.IsAny<AuthenticationEmailMessage>()))
            .Callback<AuthenticationEmailMessage>(message => queued = message)
            .Returns(true);

        var handler = new RegisterEmployeeCommandHandler(
            identity.Object, queue.Object,
            NullLogger<RegisterEmployeeCommandHandler>.Instance);

        var result = await handler.Handle(new RegisterEmployeeCommand(
            "Y12345", "Test Employee", "employee@yash.com", "Password123!")
        {
            VerificationBaseUrl = "https://employee.example.test/"
        }, CancellationToken.None);

        Assert.Equal(userId, result);
        Assert.NotNull(queued);
        Assert.Equal(AuthenticationEmailKind.Verification, queued!.Kind);
        Assert.Equal("employee@yash.com", queued.Recipient);
        Assert.Contains($"/verify-email?userId={userId}&token=token%2Bwith%26symbols", queued.Url);
        identity.VerifyAll();
        queue.Verify(x => x.TryEnqueue(It.IsAny<AuthenticationEmailMessage>()), Times.Once);
    }

    [Fact]
    public async Task Handle_WebsiteOnlyAdmin_RegistersWithoutVerificationTokenOrEmail()
    {
        var userId = Guid.NewGuid();
        var identity = new Mock<IEmployeeIdentityService>(MockBehavior.Strict);
        identity.Setup(x => x.RegisterEmployeeAsync(
                "ADMIN", "TNI Administrator", "admin.tni@yash.com", "Password123!",
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(userId);
        var queue = new Mock<IAuthenticationEmailQueue>(MockBehavior.Strict);
        var handler = new RegisterEmployeeCommandHandler(
            identity.Object, queue.Object,
            NullLogger<RegisterEmployeeCommandHandler>.Instance);

        var result = await handler.Handle(new RegisterEmployeeCommand(
            "ADMIN", "TNI Administrator", "ADMIN.TNI@YASH.COM", "Password123!"),
            CancellationToken.None);

        Assert.Equal(userId, result);
        identity.VerifyAll();
        queue.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData("")]
    [InlineData("javascript:alert(1)")]
    [InlineData("https://user:password@example.test")]
    public async Task Handle_RejectsInvalidVerificationBaseUrl_BeforeRegistration(string baseUrl)
    {
        var identity = new Mock<IEmployeeIdentityService>(MockBehavior.Strict);
        var queue = new Mock<IAuthenticationEmailQueue>(MockBehavior.Strict);
        var handler = new RegisterEmployeeCommandHandler(
            identity.Object, queue.Object,
            NullLogger<RegisterEmployeeCommandHandler>.Instance);

        await Assert.ThrowsAsync<InvalidOperationException>(() => handler.Handle(
            new RegisterEmployeeCommand("Y12345", "Test Employee", "employee@yash.com", "Password123!")
            {
                VerificationBaseUrl = baseUrl
            }, CancellationToken.None));

        identity.VerifyNoOtherCalls();
        queue.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Handle_WhenQueueRejectsVerificationEmail_FailsRegistrationFlow()
    {
        var userId = Guid.NewGuid();
        var identity = new Mock<IEmployeeIdentityService>(MockBehavior.Strict);
        identity.Setup(x => x.RegisterEmployeeAsync(
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(userId);
        identity.Setup(x => x.GenerateEmailConfirmationTokenAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync("verification-token");
        var queue = new Mock<IAuthenticationEmailQueue>(MockBehavior.Strict);
        queue.Setup(x => x.TryEnqueue(It.IsAny<AuthenticationEmailMessage>())).Returns(false);

        var handler = new RegisterEmployeeCommandHandler(
            identity.Object, queue.Object,
            NullLogger<RegisterEmployeeCommandHandler>.Instance);

        await Assert.ThrowsAsync<InvalidOperationException>(() => handler.Handle(
            new RegisterEmployeeCommand("Y12345", "Test Employee", "employee@yash.com", "Password123!")
            {
                VerificationBaseUrl = "https://employee.example.test"
            }, CancellationToken.None));
    }
}

public sealed class LoginVerificationSignalTests
{
    [Fact]
    public async Task Handle_ThrowsSpecificSignalOnlyWhenLoginServiceReportsEmailUnconfirmed()
    {
        var login = new Mock<IEmployeeLoginService>(MockBehavior.Strict);
        login.Setup(x => x.AuthenticateAsync("employee@yash.com", "correct-password", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new EmployeeLoginResult(EmployeeLoginStatus.EmailUnconfirmed));
        var jwt = new Mock<IJwtTokenService>(MockBehavior.Strict);
        var handler = new TNI.Application.Features.Authentication.Commands.LoginEmployee.LoginEmployeeCommandHandler(
            login.Object, jwt.Object);

        await Assert.ThrowsAsync<TNI.Application.Features.Authentication.Commands.LoginEmployee.EmailUnconfirmedException>(
            () => handler.Handle(new TNI.Application.Features.Authentication.Commands.LoginEmployee.LoginEmployeeCommand(
                "employee@yash.com", "correct-password"), CancellationToken.None));
        jwt.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Handle_DoesNotExposeVerificationStateForInvalidCredentials()
    {
        var login = new Mock<IEmployeeLoginService>(MockBehavior.Strict);
        login.Setup(x => x.AuthenticateAsync("employee@yash.com", "wrong-password", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new EmployeeLoginResult(EmployeeLoginStatus.InvalidCredentials));
        var jwt = new Mock<IJwtTokenService>(MockBehavior.Strict);
        var handler = new TNI.Application.Features.Authentication.Commands.LoginEmployee.LoginEmployeeCommandHandler(
            login.Object, jwt.Object);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => handler.Handle(
            new TNI.Application.Features.Authentication.Commands.LoginEmployee.LoginEmployeeCommand(
                "employee@yash.com", "wrong-password"), CancellationToken.None));
        jwt.VerifyNoOtherCalls();
    }
}
