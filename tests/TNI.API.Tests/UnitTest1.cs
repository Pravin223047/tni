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
using TNI.API.Support;
using TNI.API.Infrastructure;
using Microsoft.Extensions.Hosting;
using Azure.Extensions.AspNetCore.Configuration.Secrets;
using Azure.Security.KeyVault.Secrets;
using TNI.Application.Abstractions.Authentication;
using TNI.Application.Abstractions.Email;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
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
            new StubEmployeeIdentityService(confirmationStatus),
            new StubAuthenticationEmailQueue(),
            new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Verification:BaseUrl"] = "https://localhost" }).Build(),
            NullLogger<AuthController>.Instance);

        var result = await controller.ConfirmEmail(
            new ConfirmEmailRequest(Guid.NewGuid(), "verification-token"),
            CancellationToken.None);

        var okResult = Assert.IsType<OkObjectResult>(result);
        using var response = JsonDocument.Parse(
            JsonSerializer.Serialize(okResult.Value));

        Assert.Equal(expectedMessage, response.RootElement.GetProperty("Message").GetString());
        Assert.Equal(alreadyVerified, response.RootElement.GetProperty("AlreadyVerified").GetBoolean());
    }

    [Fact]
    public async Task ForgotPassword_AlwaysReturnsGenericResponseForUnknownEmail()
    {
        var controller = CreateController(new ClaimsPrincipal());
        var result = await controller.ForgotPassword(
            new ForgotPasswordRequest("unknown@yash.com"), CancellationToken.None);
        var ok = Assert.IsType<OkObjectResult>(result);
        using var payload = JsonDocument.Parse(JsonSerializer.Serialize(ok.Value));
        Assert.Contains("If an eligible account exists", payload.RootElement.GetProperty("Message").GetString());
    }

    [Fact]
    public async Task ResendVerification_AlwaysReturnsGenericResponseForUnknownEmail()
    {
        var controller = CreateController(new ClaimsPrincipal());
        var result = await controller.ResendVerification(
            new ResendVerificationRequest("unknown@yash.com"), CancellationToken.None);
        Assert.IsType<OkObjectResult>(result);
    }

    [Fact]
    public async Task ForgotPassword_ReturnsGenericOkWhenIdentityServiceThrows()
    {
        var controller = CreateController(new ClaimsPrincipal(), new InvalidOperationException("sensitive internal detail"));
        var result = await controller.ForgotPassword(
            new ForgotPasswordRequest("person@yash.com"), CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(result);
        using var payload = JsonDocument.Parse(JsonSerializer.Serialize(ok.Value));
        Assert.Contains("If an eligible account exists", payload.RootElement.GetProperty("Message").GetString());
    }

    [Fact]
    public async Task ResendVerification_ReturnsGenericOkWhenIdentityServiceThrows()
    {
        var controller = CreateController(new ClaimsPrincipal(), new InvalidOperationException("sensitive internal detail"));
        var result = await controller.ResendVerification(
            new ResendVerificationRequest("person@yash.com"), CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(result);
        using var payload = JsonDocument.Parse(JsonSerializer.Serialize(ok.Value));
        Assert.Contains("If an eligible account exists", payload.RootElement.GetProperty("Message").GetString());
    }

    [Fact]
    public async Task ResetPassword_ReturnsBadRequestWhenTokenIsInvalid()
    {
        var controller = CreateController(new ClaimsPrincipal());
        var result = await controller.ResetPassword(
            new ResetPasswordRequest(Guid.NewGuid(), "invalid-reset-token-123456", "NewPassword!123"),
            CancellationToken.None);
        Assert.IsType<BadRequestObjectResult>(result);
    }

    [Fact]
    public void AuthenticationRequestValidation_IsAttachedToRecordConstructorParameters()
    {
        var emailAttribute = typeof(System.ComponentModel.DataAnnotations.EmailAddressAttribute);
        var requiredAttribute = typeof(System.ComponentModel.DataAnnotations.RequiredAttribute);
        var stringLengthAttribute = typeof(System.ComponentModel.DataAnnotations.StringLengthAttribute);

        foreach (var requestType in new[] { typeof(ForgotPasswordRequest), typeof(ResendVerificationRequest) })
        {
            var emailParameter = Assert.Single(requestType.GetConstructors().Single().GetParameters());
            Assert.Contains(emailParameter.GetCustomAttributes(inherit: true), attribute => emailAttribute.IsInstanceOfType(attribute));
            Assert.Contains(emailParameter.GetCustomAttributes(inherit: true), attribute => requiredAttribute.IsInstanceOfType(attribute));
            Assert.Contains(emailParameter.GetCustomAttributes(inherit: true), attribute => stringLengthAttribute.IsInstanceOfType(attribute));
            Assert.DoesNotContain(
                requestType.GetProperty("Email")!.GetCustomAttributes(inherit: true),
                attribute => emailAttribute.IsInstanceOfType(attribute)
                    || requiredAttribute.IsInstanceOfType(attribute)
                    || stringLengthAttribute.IsInstanceOfType(attribute));
        }

        var resetParameters = typeof(ResetPasswordRequest).GetConstructors().Single().GetParameters();
        Assert.Equal(3, resetParameters.Length);
        Assert.All(resetParameters, parameter =>
            Assert.Contains(parameter.GetCustomAttributes(inherit: true), attribute => requiredAttribute.IsInstanceOfType(attribute)));
        Assert.Contains(resetParameters[1].GetCustomAttributes(inherit: true), attribute => stringLengthAttribute.IsInstanceOfType(attribute));
        Assert.Contains(resetParameters[2].GetCustomAttributes(inherit: true), attribute => stringLengthAttribute.IsInstanceOfType(attribute));
    }

    private static AuthController CreateController(ClaimsPrincipal user, Exception? recoveryException = null)
    {
        var controller = new AuthController(
            null!,
            new StubEmployeeIdentityService(EmailConfirmationStatus.Confirmed, recoveryException),
            new StubAuthenticationEmailQueue(),
            new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Verification:BaseUrl"] = "https://localhost" }).Build(),
            NullLogger<AuthController>.Instance);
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
        EmailConfirmationStatus confirmationStatus,
        Exception? recoveryException = null) : IEmployeeIdentityService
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

        public Task<(Guid UserId, string Email, string Token)?> GeneratePasswordResetTokenAsync(
            string email, CancellationToken cancellationToken) =>
            recoveryException is null
                ? Task.FromResult<(Guid, string, string)?>(null)
                : Task.FromException<(Guid, string, string)?>(recoveryException);

        public Task<bool> ResetPasswordAsync(
            Guid userId, string token, string newPassword, CancellationToken cancellationToken) => Task.FromResult(false);

        public Task<(Guid UserId, string Email, string Token)?> GenerateEmailVerificationResendTokenAsync(
            string email, CancellationToken cancellationToken) =>
            recoveryException is null
                ? Task.FromResult<(Guid, string, string)?>(null)
                : Task.FromException<(Guid, string, string)?>(recoveryException);
    }

    private sealed class StubAuthenticationEmailQueue : IAuthenticationEmailQueue
    {
        public bool TryEnqueue(AuthenticationEmailMessage message) => true;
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


public sealed class TniSaarthiChatQuotaTests
{
    [Fact]
    public void Quota_IsIndependentPerAuthenticatedUser()
    {
        var quota = new TniSaarthiChatQuota();
        var firstUser = CreateContext("employee-1", "127.0.0.1");
        var secondUser = CreateContext("employee-2", "127.0.0.1");

        for (var request = 0; request < TniSaarthiChatQuota.RequestLimit; request++)
        {
            Assert.True(quota.TryAcquire(firstUser, out _));
        }

        Assert.False(quota.TryAcquire(firstUser, out var limited));
        Assert.Equal(0, limited.Remaining);
        Assert.InRange(limited.RetryAfterSeconds, 1, limited.WindowSeconds);

        Assert.True(quota.TryAcquire(secondUser, out var independentUserStatus));
        Assert.Equal(TniSaarthiChatQuota.RequestLimit - 1, independentUserStatus.Remaining);
    }

    [Fact]
    public void Quota_UsesSlidingWindowAndReportsRemainingCooldown()
    {
        var clock = new ManualTimeProvider(
            new DateTimeOffset(2026, 12, 24, 12, 0, 0, TimeSpan.Zero));
        var quota = new TniSaarthiChatQuota(clock);
        var context = CreateContext("employee-3", "127.0.0.2");

        for (var request = 0; request < TniSaarthiChatQuota.RequestLimit; request++)
        {
            Assert.True(quota.TryAcquire(context, out _));
        }

        var blockedStatus = quota.GetStatus(context);
        Assert.Equal(0, blockedStatus.Remaining);
        Assert.Equal(600, blockedStatus.WindowSeconds);
        Assert.Equal(600, blockedStatus.RetryAfterSeconds);

        clock.Advance(TimeSpan.FromMinutes(10));
        var refreshedStatus = quota.GetStatus(context);
        Assert.Equal(TniSaarthiChatQuota.RequestLimit, refreshedStatus.Remaining);
        Assert.Equal(0, refreshedStatus.RetryAfterSeconds);
        Assert.True(quota.TryAcquire(context, out _));
    }

    [Fact]
    public void Quota_SeparatesAnonymousVisitorsByRemoteAddress()
    {
        var quota = new TniSaarthiChatQuota();
        var firstVisitor = CreateContext(null, "192.0.2.10");
        var secondVisitor = CreateContext(null, "192.0.2.11");

        for (var request = 0; request < TniSaarthiChatQuota.RequestLimit; request++)
        {
            Assert.True(quota.TryAcquire(firstVisitor, out _));
        }

        Assert.False(quota.TryAcquire(firstVisitor, out _));
        Assert.True(quota.TryAcquire(secondVisitor, out _));
    }

    private static DefaultHttpContext CreateContext(string? subject, string remoteAddress)
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress =
            System.Net.IPAddress.Parse(remoteAddress);
        if (!string.IsNullOrWhiteSpace(subject))
        {
            context.User = new ClaimsPrincipal(
                new ClaimsIdentity([new Claim("sub", subject)], "Bearer"));
        }

        return context;
    }

    private sealed class ManualTimeProvider(DateTimeOffset initialTime) : TimeProvider
    {
        private DateTimeOffset _now = initialTime;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan duration) => _now = _now.Add(duration);
    }
}


public sealed class TniSaarthiAiConcurrencyGateTests
{
    [Fact]
    public void Gate_AllowsOnlyOneInflightRequestPerVisitor_AndReleasesForNextRequest()
    {
        var gate = new TniSaarthiAiConcurrencyGate();
        var context = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(
                new ClaimsIdentity([new Claim("sub", "saarthi-test-user")], "Bearer"))
        };

        Assert.True(gate.TryAcquire(context, out var firstLease));
        Assert.NotNull(firstLease);
        Assert.False(gate.TryAcquire(context, out var overlappingLease));
        Assert.Null(overlappingLease);

        firstLease!.Dispose();

        Assert.True(gate.TryAcquire(context, out var nextLease));
        nextLease!.Dispose();
    }

    [Fact]
    public void Gate_PartitionsDifferentVisitorsIndependently()
    {
        var gate = new TniSaarthiAiConcurrencyGate();
        var first = CreateContext("visitor-one");
        var second = CreateContext("visitor-two");

        Assert.True(gate.TryAcquire(first, out var firstLease));
        Assert.True(gate.TryAcquire(second, out var secondLease));

        firstLease!.Dispose();
        secondLease!.Dispose();
    }


    [Fact]
    public void Gate_BoundsGlobalFoundryConcurrency_WithoutBlockingLocalGuidance()
    {
        var gate = new TniSaarthiAiConcurrencyGate();
        var leases = new List<IDisposable>();

        for (var index = 0; index < 8; index++)
        {
            Assert.True(gate.TryAcquire(CreateContext($"global-user-{index}"), out var lease));
            leases.Add(lease!);
        }

        Assert.False(gate.TryAcquire(CreateContext("global-user-overflow"), out var rejected));
        Assert.Null(rejected);

        leases[0].Dispose();
        Assert.True(gate.TryAcquire(CreateContext("global-user-overflow"), out var accepted));
        accepted!.Dispose();

        foreach (var lease in leases.Skip(1))
        {
            lease.Dispose();
        }
    }

    private static DefaultHttpContext CreateContext(string subject) =>
        new()
        {
            User = new ClaimsPrincipal(
                new ClaimsIdentity([new Claim("sub", subject)], "Bearer"))
        };
}


public sealed class TniSaarthiIntentRoutingTests
{
    [Fact]
    public void ExplicitVeryCriticalQuestion_IsEscalatedWithoutFoundryRouting()
    {
        Assert.True(TniSaarthiSupportKnowledge.IsVeryCriticalSupportQuestion(
            "What should I do for a very critical account or payment issue?"));
    }

    [Fact]
    public void OutsideTniQuestion_IsAnsweredLocallyWithoutFoundryRouting()
    {
        Assert.True(TniSaarthiSupportKnowledge.IsOutsideTniScope("What is Google?"));
        Assert.False(TniSaarthiSupportKnowledge.IsAmbiguousQuestion("What is Google?"));
    }

    [Fact]
    public void TniWorkflowQuestion_RemainsEligibleForTniGuidance()
    {
        Assert.False(TniSaarthiSupportKnowledge.IsOutsideTniScope(
            "How do I check my TNI application payment status?"));
    }

    [Theory]
    [InlineData("What should I do?")]
    [InlineData("How does this work?")]
    [InlineData("What is the status?")]
    public void AmbiguousQuestion_RequestsContextLocally(string question)
    {
        Assert.True(TniSaarthiSupportKnowledge.IsAmbiguousQuestion(question));
    }

    [Fact]
    public void AmbiguousDetection_DoesNotHideSpecificTniQuestions()
    {
        Assert.False(TniSaarthiSupportKnowledge.IsAmbiguousQuestion(
            "Please help me with my claim payment."));
    }

    [Fact]
    public void DocumentReviewRequired_IsNotMisclassifiedAsHrQueue()
    {
        var answered = TniSaarthiSupportKnowledge.TryGetLocalAnswer(
            "What does Review Required mean?",
            "applications",
            "Employee",
            canAccessIdentityAdministration: false,
            out var answer,
            out var citations);

        Assert.True(answered);
        Assert.Contains("Document Review Required", answer, StringComparison.Ordinal);
        Assert.Contains("no action is needed from the employee", answer, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("HR claim review queue", answer, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("applications-list", citations);
        Assert.Contains("documents-statuses", citations);
        Assert.DoesNotContain("hr-claim-review", citations);
    }

    [Fact]
    public void ReviewRequiredCitation_UsesApplicationAndDocumentGuidanceNotOnlyHrQueue()
    {
        var citations = TniSaarthiSupportKnowledge.GetSupportCitationIds(
            "applications",
            "HR Reviewer",
            "What does Review Required mean?",
            isVeryCritical: false,
            canAccessIdentityAdministration: false);

        Assert.Contains("applications-list", citations);
        Assert.Contains("documents-statuses", citations);
        Assert.Contains("hr-claim-review", citations);
    }

    [Fact]
    public void HrContactGuidance_UsesApprovedChannelWithoutInventingMailbox()
    {
        var answered = TniSaarthiSupportKnowledge.TryGetLocalAnswer(
            "How do I contact HR support?",
            "support",
            "Employee",
            canAccessIdentityAdministration: false,
            out var answer,
            out var citations);

        Assert.True(answered);
        Assert.Contains("when it is displayed", answer, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("does not guess or substitute an email address", answer, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("support-critical", citations);
    }


    [Theory]
    [InlineData("Which supporting documents are required?")]
    [InlineData("What documents do I need to upload for my claim?")]
    [InlineData("Kaun kaun se documents chahiye aur next step kya hai?")]
    [InlineData("कौन-कौन से दस्तावेज़ आवश्यक हैं और अगला चरण क्या है?")]
    [InlineData("certificate receipt bank sponsorship next")]
    public void SupportingDocumentsQuestion_ReturnsCompleteFourDocumentChecklistAndNextStep(string question)
    {
        var answered = TniSaarthiSupportKnowledge.TryGetLocalAnswer(
            question,
            "new-application",
            "Employee",
            canAccessIdentityAdministration: false,
            out var answer,
            out var citations);

        Assert.True(answered);
        Assert.Contains("Sponsorship Approval Letter", answer, StringComparison.Ordinal);
        Assert.Contains("Bank Statement", answer, StringComparison.Ordinal);
        Assert.Contains("Exam Payment Receipt", answer, StringComparison.Ordinal);
        Assert.Contains("Exam Certificate", answer, StringComparison.Ordinal);
        Assert.Contains("Step 4 (Documents)", answer, StringComparison.Ordinal);
        Assert.Contains("Step 5 (Review & Submit)", answer, StringComparison.Ordinal);
        Assert.Contains("10 MB", answer, StringComparison.Ordinal);
        Assert.Contains("policy-guide", citations);
        Assert.Contains("claim-reimbursement", citations);
        Assert.Contains("documents-upload", citations);
    }

    [Theory]
    [InlineData("Which supporting documents are required?")]
    [InlineData("Kaun kaun se documents chahiye?")]
    [InlineData("कौन-कौन से दस्तावेज़ आवश्यक हैं?")]
    public void SupportingDocumentsCitation_UsesPolicyApplicationAndUploadReferences(string question)
    {
        var citations = TniSaarthiSupportKnowledge.GetSupportCitationIds(
            "new-application",
            "Employee",
            question,
            isVeryCritical: false,
            canAccessIdentityAdministration: false);

        Assert.Equal(
            new[] { "policy-guide", "claim-reimbursement", "documents-upload" },
            citations);
    }

    [Fact]
    public void SupportingDocumentsQuestion_SignedOutUsesOnlyPublicSupportCitations()
    {
        var answered = TniSaarthiSupportKnowledge.TryGetLocalAnswer(
            "Which supporting documents are required?",
            "support",
            "Signed-out visitor",
            canAccessIdentityAdministration: false,
            out var answer,
            out var citations);

        Assert.True(answered);
        Assert.Contains("Sponsorship Approval Letter", answer, StringComparison.Ordinal);
        Assert.Contains("Exam Certificate", answer, StringComparison.Ordinal);
        Assert.Contains("support", citations);
        Assert.Contains("login", citations);
        Assert.DoesNotContain("policy-guide", citations);
        Assert.DoesNotContain("claim-reimbursement", citations);
    }

    [Fact]
    public void Greeting_DoesNotReturnIrrelevantCitation()
    {
        var answered = TniSaarthiSupportKnowledge.TryGetLocalAnswer(
            "Hi",
            "support",
            "Signed-out visitor",
            canAccessIdentityAdministration: false,
            out _,
            out var citations);

        Assert.True(answered);
        Assert.Empty(citations);
    }

    [Theory]
    [InlineData("Hi")]
    [InlineData("Hello")]
    [InlineData("Good morning")]
    [InlineData("Who are you?")]
    [InlineData("नमस्ते")]
    public void Greeting_IsResolvedLocallyWithoutAzureOrCitations(string question)
    {
        var answered = TniSaarthiSupportKnowledge.TryGetLocalAnswer(
            question,
            "support",
            "Signed-out visitor",
            canAccessIdentityAdministration: false,
            out var answer,
            out var citations);

        Assert.True(answered);
        Assert.NotEmpty(answer);
        Assert.Empty(citations);
    }

    [Fact]
    public void AccountRecoveryQuestion_IsResolvedByCuratedGuidance()
    {
        var answered = TniSaarthiSupportKnowledge.TryGetLocalAnswer(
            "How can I recover access to my account?",
            "login",
            "Signed-out visitor",
            canAccessIdentityAdministration: false,
            out var answer,
            out var citations);

        Assert.True(answered);
        Assert.Contains("Forgot password", answer, StringComparison.Ordinal);
        Assert.Contains("verification", answer, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("login", citations);
        Assert.Contains("forgot-password", citations);
    }

    [Fact]
    public void GeneralOutOfScopeQuestion_IsClassifiedForLocalRefusalNotAzure()
    {
        Assert.True(TniSaarthiSupportKnowledge.IsOutsideTniScope("What is Google?"));
        Assert.False(TniSaarthiSupportKnowledge.IsAmbiguousQuestion("What is Google?"));
    }

    [Fact]
    public void SingleWordWho_IsClarificationRatherThanAzureQuestion()
    {
        Assert.True(TniSaarthiSupportKnowledge.IsAmbiguousQuestion("who"));
    }

    [Theory]
    [InlineData("asdfgh")]
    [InlineData("qwerty")]
    [InlineData("hjdskf")]
    [InlineData("??????")]
    public void Gibberish_IsRejectedLocallyBeforeAzure(string question)
    {
        Assert.True(TniSaarthiSupportKnowledge.IsLowQualityQuestion(question));
    }

    [Theory]
    [InlineData("hi")]
    [InlineData("who")]
    [InlineData("नमस्ते")]
    [InlineData("Kaun se documents chahiye?")]
    public void ValidShortOrNonEnglishQuestions_AreNotMisclassifiedAsGibberish(string question)
    {
        Assert.False(TniSaarthiSupportKnowledge.IsLowQualityQuestion(question));
    }
}

public sealed class TniSaarthiAnswerCacheTests
{
    [Fact]
    public void CacheKey_NormalizesQuestionAndPartitionsBySessionPageRoleAndLanguage()
    {
        var firstContext = CreateContext("session-1", "employee-1");
        var equivalentContext = CreateContext("session-1", "employee-1");
        var otherSession = CreateContext("session-2", "employee-1");

        var first = TniSaarthiSupportKnowledge.CreateAnswerCacheKey(
            firstContext, "Employee", "documents", "Which supporting documents are required?");
        var normalized = TniSaarthiSupportKnowledge.CreateAnswerCacheKey(
            equivalentContext, "Employee", "documents", " WHICH supporting documents are required! ");
        var differentSession = TniSaarthiSupportKnowledge.CreateAnswerCacheKey(
            otherSession, "Employee", "documents", "Which supporting documents are required?");
        var differentPage = TniSaarthiSupportKnowledge.CreateAnswerCacheKey(
            firstContext, "Employee", "applications", "Which supporting documents are required?");
        var differentRole = TniSaarthiSupportKnowledge.CreateAnswerCacheKey(
            firstContext, "HR Reviewer", "documents", "Which supporting documents are required?");
        var differentLanguage = TniSaarthiSupportKnowledge.CreateAnswerCacheKey(
            firstContext, "Employee", "documents", "Kaun se supporting documents chahiye?");

        Assert.Equal(first, normalized);
        Assert.NotEqual(first, differentSession);
        Assert.NotEqual(first, differentPage);
        Assert.NotEqual(first, differentRole);
        Assert.NotEqual(first, differentLanguage);
    }

    [Fact]
    public async Task IdenticalConcurrentRequests_AreCoalescedAndCached()
    {
        var cache = new TniSaarthiAnswerCache();
        var completion = new TaskCompletionSource<TniSaarthiCachedAnswer>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var factoryCalls = 0;
        Task<TniSaarthiCachedAnswer> Factory()
        {
            Interlocked.Increment(ref factoryCalls);
            return completion.Task;
        }

        var first = cache.GetOrCreateAsync("same-key", Factory, CancellationToken.None);
        var second = cache.GetOrCreateAsync("same-key", Factory, CancellationToken.None);
        completion.SetResult(new TniSaarthiCachedAnswer(
            "Cached TNI guidance", false, ["documents-statuses"], "ai"));

        var results = await Task.WhenAll(first, second);
        var third = await cache.GetOrCreateAsync(
            "same-key",
            () => throw new InvalidOperationException("A cached request must not call the provider."),
            CancellationToken.None);

        Assert.Equal(1, factoryCalls);
        Assert.Equal("Cached TNI guidance", results[0].Answer);
        Assert.Equal(results[0], results[1]);
        Assert.Equal(results[0], third);
    }

    [Fact]
    public async Task NonAiFallback_IsNotRetainedAsSuccessfulAiCacheEntry()
    {
        var cache = new TniSaarthiAnswerCache();
        var calls = 0;

        async Task<TniSaarthiCachedAnswer> Factory()
        {
            Interlocked.Increment(ref calls);
            await Task.Yield();
            return new TniSaarthiCachedAnswer("Local fallback", false, [], "curated");
        }

        await cache.GetOrCreateAsync("fallback-key", Factory, CancellationToken.None);
        await cache.GetOrCreateAsync("fallback-key", Factory, CancellationToken.None);

        Assert.Equal(2, calls);
    }

    private static DefaultHttpContext CreateContext(string sessionId, string subject)
    {
        var context = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim("sub", subject),
                new Claim("TniSessionId", sessionId)
            ], "Bearer"))
        };
        context.Connection.RemoteIpAddress = System.Net.IPAddress.Loopback;
        return context;
    }
}


public sealed class AzureConfigurationBootstrapperTests
{
    [Fact]
    public void GetConfiguredSourceNames_ReportsOnlyConfiguredAzureEndpoints()
    {
        var configuration = new ConfigurationManager();
        Assert.Empty(AzureConfigurationBootstrapper.GetConfiguredSourceNames(configuration));

        configuration["Azure:AppConfiguration:Endpoint"] = "https://example.azconfig.io";
        Assert.Equal(
            new[] { "Azure App Configuration" },
            AzureConfigurationBootstrapper.GetConfiguredSourceNames(configuration));

        configuration["Azure:KeyVault:VaultUri"] = "https://example.vault.azure.net/";
        Assert.Equal(
            new[] { "Azure App Configuration", "Azure Key Vault" },
            AzureConfigurationBootstrapper.GetConfiguredSourceNames(configuration));
    }

    [Theory]
    [InlineData("Development", "AzureCliCredential")]
    [InlineData("Production", "ManagedIdentityCredential")]
    public void CredentialSelection_IsEnvironmentSpecific(string environmentName, string expectedCredential)
    {
        Assert.Equal(expectedCredential,
            AzureConfigurationBootstrapper.GetCredentialType(new TestHostEnvironment(environmentName)));
    }

    [Fact]
    public void LegacyAppConfigurationAliases_MapToCanonicalKeys()
    {
        var appConfiguration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["EmailSettings:SmtpHost"] = "smtp.example.test",
                ["EmailSettings:FromName"] = "TNI Mail",
                ["OpenAI:Enabled"] = "true",
                ["OpenAI:Provider"] = "AzureAIFoundry",
                ["OpenAI:Endpoint"] = "https://example.openai.azure.com/",
                ["OpenAI:DeploymentName"] = "tni-model"
            })
            .Build();

        var aliases = AzureConfigurationBootstrapper.GetLegacyAliasValues(appConfiguration);

        Assert.Equal("smtp.example.test", aliases["EmailSettings:SmtpServer"]);
        Assert.Equal("TNI Mail", aliases["EmailSettings:SenderName"]);
        Assert.Equal("true", aliases["StructuredDocumentModel:Enabled"]);
        Assert.Equal("AzureAIFoundry", aliases["StructuredDocumentModel:Provider"]);
        Assert.Equal("https://example.openai.azure.com/", aliases["StructuredDocumentModel:Endpoint"]);
        Assert.Equal("tni-model", aliases["StructuredDocumentModel:DeploymentName"]);
    }

    [Fact]
    public void CanonicalAppConfigurationKeys_TakePrecedenceOverLegacyAliases()
    {
        var appConfiguration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["EmailSettings:SmtpHost"] = "legacy.example.test",
                ["EmailSettings:SmtpServer"] = "canonical.example.test",
                ["EmailSettings:FromName"] = "Legacy name",
                ["EmailSettings:SenderName"] = "Canonical name"
            })
            .Build();

        var aliases = AzureConfigurationBootstrapper.GetLegacyAliasValues(appConfiguration);

        Assert.DoesNotContain("EmailSettings:SmtpServer", aliases.Keys);
        Assert.DoesNotContain("EmailSettings:SenderName", aliases.Keys);
    }

    [Fact]
    public void AddSources_WithoutEndpoints_UsesNoAzureProvider()
    {
        var configuration = new ConfigurationManager();
        var sources = AzureConfigurationBootstrapper.AddSources(
            configuration, new TestHostEnvironment("Development"), NullLogger.Instance);

        Assert.False(sources.AppConfigurationLoaded);
        Assert.False(sources.KeyVaultLoaded);
    }

    [Fact]
    public void AddSources_WithoutEndpoints_FailsProductionWithCorrelationId()
    {
        var configuration = new ConfigurationManager();
        var exception = Assert.Throws<InvalidOperationException>(() =>
            AzureConfigurationBootstrapper.AddSources(
                configuration, new TestHostEnvironment("Production"), NullLogger.Instance));

        Assert.Contains("CorrelationId=", exception.Message);
    }

    [Fact]
    public void EnsureJwtSigningKey_DoesNotTrustNonKeyVaultConfigurationInProduction()
    {
        var configuration = new ConfigurationManager();
        var environment = new TestHostEnvironment("Production");
        configuration["Jwt:SecretKey"] = Convert.ToBase64String(
            System.Security.Cryptography.RandomNumberGenerator.GetBytes(48));

        Assert.Throws<InvalidOperationException>(() =>
            AzureConfigurationBootstrapper.EnsureJwtSigningKey(
                configuration, environment, NullLogger.Instance, keyVaultConfiguration: null));
    }

    [Fact]
    public void EnsureJwtSigningKey_UsesEphemeralKeyOnlyForDevelopmentFallback()
    {
        var configuration = new ConfigurationManager();
        var logger = NullLogger.Instance;
        var environment = new TestHostEnvironment("Development");
        configuration["Jwt:SecretKey"] = Convert.ToBase64String(
            System.Security.Cryptography.RandomNumberGenerator.GetBytes(48));

        var loadedFromAzure = AzureConfigurationBootstrapper.EnsureJwtSigningKey(
            configuration, environment, logger, keyVaultConfiguration: null);
        var firstKey = configuration["Jwt:SecretKey"];

        Assert.False(loadedFromAzure);
        Assert.NotNull(firstKey);
        Assert.True(System.Text.Encoding.UTF8.GetByteCount(firstKey) >= 32);

        var secondConfiguration = new ConfigurationManager();
        AzureConfigurationBootstrapper.EnsureJwtSigningKey(
            secondConfiguration, environment, logger, keyVaultConfiguration: null);
        Assert.NotEqual(firstKey, secondConfiguration["Jwt:SecretKey"]);
    }

    [Fact]
    public void EnsureJwtSigningKey_RejectsMissingProductionSecretWithCorrelationId()
    {
        var configuration = new ConfigurationManager();
        var environment = new TestHostEnvironment("Production");

        var exception = Assert.Throws<InvalidOperationException>(() =>
            AzureConfigurationBootstrapper.EnsureJwtSigningKey(
                configuration, environment, NullLogger.Instance, keyVaultConfiguration: null));

        Assert.Contains("CorrelationId=", exception.Message);
        Assert.Null(configuration["Jwt:SecretKey"]);
    }

    [Theory]
    [InlineData("Jwt--SecretKey", "Jwt:SecretKey")]
    [InlineData("EmailSettings--Password", "EmailSettings:Password")]
    [InlineData("EmailSettings--SenderEmail", "EmailSettings:SenderEmail")]
    [InlineData("Identity--InitialAdminEmail", "Identity:InitialAdminEmail")]
    public void KeyVaultSecretNames_MapToExpectedConfigurationKeys(
        string secretName, string configurationKey)
    {
        var manager = new KeyVaultSecretManager();
        Assert.Equal(configurationKey, manager.GetKey(new KeyVaultSecret(secretName, string.Empty)));
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("short", false)]
    [InlineData("a-key-that-is-at-least-32-bytes-long", true)]
    public void IsValidJwtSigningKey_EnforcesMinimumKeyLength(string? key, bool expected)
    {
        Assert.Equal(expected, AzureConfigurationBootstrapper.IsValidJwtSigningKey(key));
    }

    private sealed class TestHostEnvironment(string environmentName) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;
        public string ApplicationName { get; set; } = "TNI.API.Tests";
        public string ContentRootPath { get; set; } = string.Empty;
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } =
            new Microsoft.Extensions.FileProviders.NullFileProvider();
    }
}
