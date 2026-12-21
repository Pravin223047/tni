using System.Text.Json;
using System.Security.Claims;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Routing;

using TNI.API.Contracts.Authentication;
using TNI.API.Controllers;
using TNI.API.Validation;
using TNI.Application.Abstractions.Authentication;
using TNI.Application.Features.CreateApplication.Commands;

namespace TNI.API.Tests;

public class AuthControllerTests
{
    [Fact]
    public void GetCurrentUser_ReturnsAuthenticatedUserClaims()
    {
        var userId = Guid.NewGuid();
        var controller = CreateController(new ClaimsPrincipal(
            new ClaimsIdentity(
            [
                new Claim(ClaimTypes.NameIdentifier, userId.ToString()),
                new Claim(ClaimTypes.Name, "Test Employee"),
                new Claim(ClaimTypes.Email, "employee@example.com"),
                new Claim("employeeId", "YASH-001")
            ],
            "Bearer")));

        var result = controller.GetCurrentUser();

        var okResult = Assert.IsType<OkObjectResult>(result.Result);
        var response = Assert.IsType<CurrentUserResponse>(okResult.Value);
        Assert.True(response.IsAuthenticated);
        Assert.Equal(userId, response.UserId);
        Assert.Equal("YASH-001", response.EmployeeId);
        Assert.Equal("Test Employee", response.FullName);
        Assert.Equal("employee@example.com", response.Email);
    }

    [Fact]
    public void GetCurrentUser_WithoutUserIdClaim_ReturnsUnauthorized()
    {
        var controller = CreateController(new ClaimsPrincipal(
            new ClaimsIdentity([new Claim(ClaimTypes.Name, "Test Employee")], "Bearer")));

        var result = controller.GetCurrentUser();

        Assert.IsType<UnauthorizedObjectResult>(result.Result);
    }

    [Theory]
    [InlineData(
        EmailConfirmationStatus.Confirmed,
        false,
        "Your company email has been verified successfully.")]
    [InlineData(
        EmailConfirmationStatus.AlreadyVerified,
        true,
        "Your email is already registered and verified.")]
    public async Task ConfirmEmail_ReturnsCorrectConfirmationState(
        EmailConfirmationStatus confirmationStatus,
        bool alreadyVerified,
        string expectedMessage)
    {
        var controller = new AuthController(
            null!,
            new StubEmployeeIdentityService(confirmationStatus));

        var result = await controller.ConfirmEmail(
            new ConfirmEmailRequest(Guid.NewGuid(), "verification-token"),
            CancellationToken.None);

        var okResult = Assert.IsType<OkObjectResult>(result);
        using var response = JsonDocument.Parse(
            JsonSerializer.Serialize(okResult.Value));

        Assert.Equal(expectedMessage, response.RootElement.GetProperty("Message").GetString());
        Assert.Equal(alreadyVerified, response.RootElement.GetProperty("AlreadyVerified").GetBoolean());
    }

    private static AuthController CreateController(ClaimsPrincipal user)
    {
        var controller = new AuthController(
            null!,
            new StubEmployeeIdentityService(EmailConfirmationStatus.Confirmed));
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = user
            }
        };
        return controller;
    }

    private sealed class StubEmployeeIdentityService(
        EmailConfirmationStatus confirmationStatus) : IEmployeeIdentityService
    {
        public Task<Guid> RegisterEmployeeAsync(
            string employeeId,
            string fullName,
            string email,
            string password,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<string> GenerateEmailConfirmationTokenAsync(
            Guid userId,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<EmailConfirmationStatus> ConfirmEmailAsync(
            Guid userId,
            string token,
            CancellationToken cancellationToken) =>
            Task.FromResult(confirmationStatus);
    }
}

public sealed class ApiRequestValidationTests
{
    [Fact]
    public void Deserialize_WithIsoDateFields_ParsesApplicationDates()
    {
        const string requestBody = """
            {
              "certificationName": "Azure Developer Associate",
              "provider": "Microsoft",
              "examCode": "AZ-204",
              "category": "Cloud Computing",
              "examDate": "2026-12-10",
              "result": "Pending",
              "approvedAmount": 20000,
              "approvalReference": "SCH-2026-001",
              "approvalDate": "2026-12-10",
              "scholarshipNotes": null,
              "originalExamFee": 20000,
              "discountAmount": 0,
              "taxAmount": 0,
              "actualAmountPaid": 20000,
              "paymentNotes": null
            }
            """;

        var command = JsonSerializer.Deserialize<CreateApplicationCommand>(
            requestBody,
            new JsonSerializerOptions(JsonSerializerDefaults.Web));

        Assert.NotNull(command);
        Assert.Equal(new DateOnly(2026, 12, 10), command.ExamDate);
        Assert.Equal(new DateOnly(2026, 12, 10), command.ApprovalDate);
    }

    [Fact]
    public void InvalidModelState_WithInvalidDate_ReturnsFieldSpecificGuidance()
    {
        var modelState = new ModelStateDictionary();
        modelState.AddModelError(
            "$.approvalDate",
            "The JSON value could not be converted.");
        modelState.AddModelError("command", "The command field is required.");
        var context = new ActionContext(
            new DefaultHttpContext(),
            new RouteData(),
            new ActionDescriptor(),
            modelState);

        var result = ApiValidationResponseFactory.Create(context);

        var badRequest = Assert.IsType<BadRequestObjectResult>(result);
        var problem = Assert.IsType<ValidationProblemDetails>(badRequest.Value);
        Assert.Contains("approvalDate", problem.Errors.Keys);
        Assert.DoesNotContain("command", problem.Errors.Keys);
        Assert.Contains("yyyy-MM-dd", Assert.Single(problem.Errors["approvalDate"]));
        Assert.Equal(StatusCodes.Status400BadRequest, problem.Status);
    }

    [Fact]
    public void InvalidModelState_WithMissingBody_ReturnsBodyRequiredError()
    {
        var modelState = new ModelStateDictionary();
        modelState.AddModelError("command", "The command field is required.");
        var context = new ActionContext(
            new DefaultHttpContext(),
            new RouteData(),
            new ActionDescriptor(),
            modelState);

        var result = ApiValidationResponseFactory.Create(context);

        var badRequest = Assert.IsType<BadRequestObjectResult>(result);
        var problem = Assert.IsType<ValidationProblemDetails>(badRequest.Value);
        Assert.Contains("body", problem.Errors.Keys);
        Assert.Equal(
            "A JSON request body is required.",
            Assert.Single(problem.Errors["body"]));
    }
}
