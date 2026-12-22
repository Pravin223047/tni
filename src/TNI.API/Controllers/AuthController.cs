using System.Security.Claims;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Configuration;
using TNI.Application.Abstractions.Email;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using TNI.Application.Features.Authentication.Commands.RegisterEmployee;
using TNI.Application.Features.Authentication.Commands.LoginEmployee;

using TNI.Application.Abstractions.Authentication;
using TNI.API.Contracts.Authentication;

namespace TNI.API.Controllers;

[ApiController]
[Route("api/auth")]
public sealed class AuthController : ControllerBase
{
    private readonly ISender _sender;
    private readonly IEmployeeIdentityService _employeeIdentityService;
    private readonly IEmailSender _emailSender;
    private readonly IConfiguration _configuration;
    private readonly ILogger<AuthController> _logger;

    public AuthController(
        ISender sender,
        IEmployeeIdentityService employeeIdentityService,
        IEmailSender emailSender,
        IConfiguration configuration,
        ILogger<AuthController> logger)
    {
        _sender = sender;
        _employeeIdentityService = employeeIdentityService;
        _emailSender = emailSender;
        _configuration = configuration;
        _logger = logger;
    }

    [Authorize]
    [HttpGet("me")]
    [ProducesResponseType(typeof(CurrentUserResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public ActionResult<CurrentUserResponse> GetCurrentUser()
    {
        var userIdClaim = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(userIdClaim, out var userId))
        {
            return Unauthorized(new { Message = "The access token does not contain a valid user ID." });
        }

        var response = new CurrentUserResponse(
            IsAuthenticated: true,
            UserId: userId,
            EmployeeId: User.FindFirst("employeeId")?.Value
                ?? User.FindFirst("EmployeeId")?.Value,
            FullName: User.FindFirstValue(ClaimTypes.Name),
            Email: User.FindFirstValue(ClaimTypes.Email));

        return Ok(response);
    }


    private const string RecoveryMessage =
        "If an eligible account exists for that email address, instructions will be sent shortly.";

    [HttpPost("forgot-password")]
    [EnableRateLimiting("auth-recovery")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> ForgotPassword(
        [FromBody] ForgotPasswordRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var reset = await _employeeIdentityService.GeneratePasswordResetTokenAsync(
                request.Email, cancellationToken);
            if (reset is not null)
            {
                var baseUrl = GetHttpsBaseUrl();
                var resetUrl = $"{baseUrl}/reset-password?userId={reset.Value.UserId}&token={Uri.EscapeDataString(reset.Value.Token)}";
                await _emailSender.SendPasswordResetEmailAsync(
                    reset.Value.Email, resetUrl, cancellationToken);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogError(exception, "Password recovery request could not be completed.");
        }

        return Ok(new { Message = RecoveryMessage });
    }

    [HttpPost("reset-password")]
    [EnableRateLimiting("auth-recovery")]
    public async Task<IActionResult> ResetPassword(
        [FromBody] ResetPasswordRequest request,
        CancellationToken cancellationToken)
    {
        var succeeded = await _employeeIdentityService.ResetPasswordAsync(
            request.UserId, request.Token, request.NewPassword, cancellationToken);
        return succeeded
            ? Ok(new { Message = "Your password has been reset. You can now sign in." })
            : BadRequest(new { Message = "The reset link is invalid or expired. Request a new password reset link." });
    }

    [HttpPost("resend-verification")]
    [EnableRateLimiting("auth-recovery")]
    public async Task<IActionResult> ResendVerification(
        [FromBody] ResendVerificationRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var verification = await _employeeIdentityService.GenerateEmailVerificationResendTokenAsync(
                request.Email, cancellationToken);
            if (verification is not null)
            {
                var baseUrl = GetHttpsBaseUrl();
                var url = $"{baseUrl}/verify-email?userId={verification.Value.UserId}&token={Uri.EscapeDataString(verification.Value.Token)}";
                await _emailSender.SendVerificationEmailAsync(
                    verification.Value.Email, url, cancellationToken);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogError(exception, "Verification resend request could not be completed.");
        }

        return Ok(new { Message = RecoveryMessage });
    }

    private string GetHttpsBaseUrl()
    {
        var value = _configuration["Verification:BaseUrl"];
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
        {
            throw new InvalidOperationException("A valid HTTPS Verification:BaseUrl is required.");
        }
        return uri.ToString().TrimEnd('/');
    }

    [HttpPost("register")]
    public async Task<IActionResult> Register(
        [FromBody] RegisterEmployeeCommand command,
        CancellationToken cancellationToken)
    {
        try
        {
            var userId = await _sender.Send(command, cancellationToken);
            return Created(
                $"/api/auth/users/{userId}",
                new
                {
                    Message = "Registration successful. An email verification link has been sent to your registered company email.",
                    UserId = userId
                });
        }
        catch (EmployeeAlreadyExistsException exception)
        {
            return Conflict(new { Message = exception.Message });
        }
    }

    [HttpPost("confirm-email")]
    public async Task<IActionResult> ConfirmEmail(
        [FromBody] ConfirmEmailRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var confirmationStatus = await _employeeIdentityService.ConfirmEmailAsync(
                request.UserId,
                request.Token,
                cancellationToken);

            if (confirmationStatus == EmailConfirmationStatus.AlreadyVerified)
            {
                return Ok(new
                {
                    Message = "Your email is already registered and verified.",
                    AlreadyVerified = true
                });
            }

            if (confirmationStatus == EmailConfirmationStatus.Failed)
            {
                return BadRequest(new { Message = "Email confirmation failed. Link may be invalid or expired." });
            }

            return Ok(new
            {
                Message = "Your company email has been verified successfully.",
                AlreadyVerified = false
            });
        }
        catch (InvalidOperationException exception)
        {
            return BadRequest(new { Message = exception.Message });
        }
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login(
        [FromBody] LoginEmployeeCommand command,
        CancellationToken cancellationToken)
    {
        try
        {
            var response = await _sender.Send(command, cancellationToken);
            return Ok(response);
        }
        catch (EmailUnconfirmedException)
        {
            // This response is emitted only after the password was successfully verified.
            // Unknown users and incorrect passwords retain the generic response below.
            return Unauthorized(new
            {
                Code = "email_unconfirmed",
                Message = "Invalid credentials or account is not verified."
            });
        }
        catch (UnauthorizedAccessException)
        {
            return Unauthorized(new { Message = "Invalid credentials or account is not verified." });
        }
    }
}
 