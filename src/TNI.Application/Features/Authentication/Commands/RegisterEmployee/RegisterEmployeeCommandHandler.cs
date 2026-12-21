using System.Net;

using MediatR;

using Microsoft.Extensions.Configuration;

using TNI.Application.Abstractions.Authentication;

using TNI.Application.Abstractions.Email;

namespace TNI.Application.Features.Authentication.Commands.RegisterEmployee;

public sealed class RegisterEmployeeCommandHandler

    : IRequestHandler<RegisterEmployeeCommand, Guid>

{

    private readonly IEmployeeIdentityService _identityService;

    private readonly IEmailSender _emailSender;

    private readonly IConfiguration _configuration;

    public RegisterEmployeeCommandHandler(

        IEmployeeIdentityService identityService,

        IEmailSender emailSender,

        IConfiguration configuration)

    {

        _identityService = identityService;

        _emailSender = emailSender;

        _configuration = configuration;

    }

    public async Task<Guid> Handle(

        RegisterEmployeeCommand request,

        CancellationToken cancellationToken)

    {
        var baseUrl = _configuration["Verification:BaseUrl"];

        if (string.IsNullOrWhiteSpace(baseUrl) ||

            !Uri.TryCreate(baseUrl, UriKind.Absolute, out var baseUri) ||

            baseUri.Scheme != Uri.UriSchemeHttps)

        {

            throw new InvalidOperationException(

                "A valid HTTPS verification base URL is required.");

        }

        // 1. Create the employee account.

        var userId = await _identityService.RegisterEmployeeAsync(

            request.EmployeeId,

            request.FullName,

            request.Email,

            request.Password,

            cancellationToken);

        // 2. Generate the Identity confirmation token.

        var token = await _identityService

            .GenerateEmailConfirmationTokenAsync(

                userId,

                cancellationToken);

        // 3. Construct the verification link.

        var verificationUrl =

            $"{baseUri.ToString().TrimEnd('/')}/verify-email" +

            $"?userId={userId}" +

            $"&token={WebUtility.UrlEncode(token)}";

        // 5. Send the verification email.

        await _emailSender.SendVerificationEmailAsync(

            request.Email,

            verificationUrl,

            cancellationToken);

        return userId;

    }

}