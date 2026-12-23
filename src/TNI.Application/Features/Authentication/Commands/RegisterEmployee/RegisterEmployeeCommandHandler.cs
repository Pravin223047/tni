using System.Net;
using MediatR;
using Microsoft.Extensions.Logging;
using TNI.Application.Abstractions.Authentication;
using TNI.Application.Abstractions.Email;

namespace TNI.Application.Features.Authentication.Commands.RegisterEmployee;

public sealed class RegisterEmployeeCommandHandler(
    IEmployeeIdentityService identityService,
    IAuthenticationEmailQueue emailQueue,
    ILogger<RegisterEmployeeCommandHandler> logger)
    : IRequestHandler<RegisterEmployeeCommand, Guid>
{
    public async Task<Guid> Handle(RegisterEmployeeCommand request, CancellationToken cancellationToken)
    {
        if (!Uri.TryCreate(request.VerificationBaseUrl, UriKind.Absolute, out var baseUri) ||
            (baseUri.Scheme != Uri.UriSchemeHttps && baseUri.Scheme != Uri.UriSchemeHttp) ||
            !string.IsNullOrEmpty(baseUri.UserInfo))
            throw new InvalidOperationException("A valid HTTP(S) verification base URL is required.");

        var userId = await identityService.RegisterEmployeeAsync(
            request.EmployeeId, request.FullName, request.Email, request.Password, cancellationToken);
        var token = await identityService.GenerateEmailConfirmationTokenAsync(userId, cancellationToken);
        var url = $"{baseUri.ToString().TrimEnd('/')}/verify-email?userId={userId}&token={WebUtility.UrlEncode(token)}";
        var traceId = System.Diagnostics.Activity.Current?.TraceId.ToString() ?? Guid.NewGuid().ToString("N");
        if (!emailQueue.TryEnqueue(new AuthenticationEmailMessage(
            AuthenticationEmailKind.Verification, request.Email, url, traceId)))
            throw new InvalidOperationException("Verification email queue is unavailable.");
        logger.LogInformation("Registration verification email queued. TraceId={TraceId}", traceId);
        return userId;
    }
}
