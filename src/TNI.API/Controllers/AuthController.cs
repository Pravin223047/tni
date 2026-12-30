using System.Security.Claims;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Configuration;
using TNI.Application.Abstractions.Email;
using TNI.API.Infrastructure;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using TNI.Application.Features.Authentication.Commands.RegisterEmployee;
using TNI.Application.Features.Authentication.Commands.LoginEmployee;

using TNI.Application.Abstractions.Authentication;
using TNI.Domain.Policies;
using TNI.API.Contracts.Authentication;

namespace TNI.API.Controllers;

[ApiController]
[Route("api/auth")]
public sealed class AuthController : ControllerBase
{
    private readonly ISender _sender;
    private readonly IEmployeeIdentityService _employeeIdentityService;
    private readonly IAuthenticationEmailQueue _emailQueue;
    private readonly IConfiguration _configuration;
    private readonly ILogger<AuthController> _logger;

    public AuthController(
        ISender sender,
        IEmployeeIdentityService employeeIdentityService,
        IAuthenticationEmailQueue emailQueue,
        IConfiguration configuration,
        ILogger<AuthController> logger)
    {
        _sender = sender;
        _employeeIdentityService = employeeIdentityService;
        _emailQueue = emailQueue;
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


    private string GetCorrelationId() =>
        Response.Headers["X-Correlation-ID"].FirstOrDefault()
        ?? Request.Headers["X-Correlation-ID"].FirstOrDefault()
        ?? System.Diagnostics.Activity.Current?.TraceId.ToString()
        ?? HttpContext.TraceIdentifier;

    private const string RecoveryMessage =
        "If an eligible account exists for that email address, instructions will be sent shortly.";

    [AllowAnonymous]
    [HttpPost("forgot-password")]
    [EnableRateLimiting("auth-recovery")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> ForgotPassword(
        [FromBody] ForgotPasswordRequest request, CancellationToken cancellationToken)
    {
        var traceId = GetCorrelationId();
        var stage = "IdentityTokenGeneration";
        try
        {
            var reset = await _employeeIdentityService.GeneratePasswordResetTokenAsync(request.Email, cancellationToken);
            if (reset is not null)
            {
                stage = "FrontendOriginResolution";
                var origin = AuthenticationFrontendOriginResolver.Resolve(Request, _configuration);
                stage = "RecoveryLinkBuilding";
                var link = AuthenticationLinkBuilder.Build(origin, "/reset-password", reset.Value.UserId, reset.Value.Token);
                stage = "QueueEnqueue";
                if (!_emailQueue.TryEnqueue(new AuthenticationEmailMessage(
                    AuthenticationEmailKind.PasswordReset, reset.Value.Email, link, traceId)))
                    _logger.LogError("Password reset email queue rejected. Stage={Stage} TraceId={TraceId}", stage, traceId);
                else
                    _logger.LogInformation("Password reset email queued. Stage={Stage} TraceId={TraceId}", stage, traceId);
            }
            else _logger.LogDebug("Password reset produced no message. Reason=IneligibleOrUnknown TraceId={TraceId}", traceId);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            _logger.LogError("Password recovery failed. Stage={Stage} ExceptionType={ExceptionType} Details={SanitizedExceptionDetails} CorrelationId={CorrelationId}",
                stage, ex.GetType().Name, AuthenticationEmailDiagnosticFormatter.Format(ex, request.Email,
                    _configuration["EmailSettings:Password"], _configuration["EmailSettings:SenderEmail"]), traceId);
        }
        Response.Headers["Cache-Control"] = "no-store";
        return Ok(new { Message = RecoveryMessage });
    }

    [AllowAnonymous]
    [HttpPost("reset-password")]
    [EnableRateLimiting("auth-recovery")]
    public async Task<IActionResult> ResetPassword(
        [FromBody] ResetPasswordRequest request, CancellationToken cancellationToken)
    {
        var traceId = GetCorrelationId();
        try
        {
            var succeeded = await _employeeIdentityService.ResetPasswordAsync(
                request.UserId, request.Token, request.NewPassword, cancellationToken);
            _logger.LogInformation("Password reset evaluated. Succeeded={Succeeded} TraceId={TraceId}", succeeded, traceId);
            Response.Headers["Cache-Control"] = "no-store";
            return succeeded
                ? Ok(new { Message = "Your password has been reset. You can now sign in." })
                : BadRequest(new { Message = "The reset link is invalid, expired, or already used. Request a new link." });
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            _logger.LogError("Password reset failed. ExceptionType={ExceptionType} CorrelationId={CorrelationId}", ex.GetType().Name, traceId);
            return BadRequest(new { Message = "The reset link is invalid, expired, or already used. Request a new link." });
        }
    }

    [AllowAnonymous]
    [HttpPost("resend-verification")]
    [EnableRateLimiting("auth-recovery")]
    public async Task<IActionResult> ResendVerification(
        [FromBody] ResendVerificationRequest request, CancellationToken cancellationToken)
    {
        var traceId = GetCorrelationId();
        var stage = "IdentityTokenGeneration";
        try
        {
            var verification = await _employeeIdentityService.GenerateEmailVerificationResendTokenAsync(request.Email, cancellationToken);
            if (verification is not null)
            {
                stage = "FrontendOriginResolution";
                var origin = AuthenticationFrontendOriginResolver.Resolve(Request, _configuration);
                stage = "RecoveryLinkBuilding";
                var link = AuthenticationLinkBuilder.Build(origin, "/verify-email", verification.Value.UserId, verification.Value.Token);
                stage = "QueueEnqueue";
                if (!_emailQueue.TryEnqueue(new AuthenticationEmailMessage(
                    AuthenticationEmailKind.Verification, verification.Value.Email, link, traceId)))
                    _logger.LogError("Verification email queue rejected. Stage={Stage} TraceId={TraceId}", stage, traceId);
                else
                    _logger.LogInformation("Verification email queued. Stage={Stage} TraceId={TraceId}", stage, traceId);
            }
            else _logger.LogDebug("Verification resend produced no message. Reason=IneligibleOrAlreadyVerified TraceId={TraceId}", traceId);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            _logger.LogError("Verification resend failed. Stage={Stage} ExceptionType={ExceptionType} Details={SanitizedExceptionDetails} CorrelationId={CorrelationId}",
                stage, ex.GetType().Name, AuthenticationEmailDiagnosticFormatter.Format(ex, request.Email,
                    _configuration["EmailSettings:Password"], _configuration["EmailSettings:SenderEmail"]), traceId);
        }
        Response.Headers["Cache-Control"] = "no-store";
        return Ok(new { Message = RecoveryMessage });
    }

    [AllowAnonymous]
    [EnableRateLimiting("auth-registration")]
    [HttpPost("register")]
    public async Task<IActionResult> Register(
        [FromBody] RegisterEmployeeCommand command,
        CancellationToken cancellationToken)
    {
        var traceId = GetCorrelationId();
        var stage = "FrontendOriginResolution";
        try
        {
            var origin = AuthenticationFrontendOriginResolver.Resolve(Request, _configuration);
            stage = "IdentityRegistrationAndEmailQueue";
            var userId = await _sender.Send(command with { VerificationBaseUrl = origin }, cancellationToken);
            var isWebsiteAdmin = TniAdminPolicy.IsAdminEmail(command.Email);
            _logger.LogInformation(
                isWebsiteAdmin
                    ? "Website-only administrator registration completed. TraceId={TraceId}"
                    : "Registration completed and verification email queued. TraceId={TraceId}",
                traceId);
            return Created(
                $"/api/auth/users/{userId}",
                new
                {
                    Message = isWebsiteAdmin
                        ? "Administrator account created. Sign in with the password you just set; no email verification is required."
                        : "Registration successful. An email verification link has been sent to your registered company email.",
                    UserId = userId
                });
        }
        catch (EmployeeAlreadyExistsException exception)
        {
            _logger.LogInformation("Registration rejected. Reason=EmployeeAlreadyExists TraceId={TraceId}", traceId);
            return Conflict(new { Message = exception.Message });
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogError(exception,
                "Registration failed. Stage={Stage} ExceptionType={ExceptionType} TraceId={TraceId}",
                stage, exception.GetType().Name, traceId);
            throw;
        }
    }

    [AllowAnonymous]
    [EnableRateLimiting("auth-verification")]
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

    [AllowAnonymous]
    [EnableRateLimiting("auth-login")]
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
 