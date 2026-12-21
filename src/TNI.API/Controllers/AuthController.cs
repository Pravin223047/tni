using System.Security.Claims;

using Microsoft.AspNetCore.Authorization;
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

    public AuthController(ISender sender, IEmployeeIdentityService employeeIdentityService)
    {
        _sender = sender;
        _employeeIdentityService = employeeIdentityService;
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
        catch (UnauthorizedAccessException)
        {
            return Unauthorized(new { Message = "Invalid credentials or account is not verified." });
        }
    }
}
 