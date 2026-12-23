using MailKit.Net.Smtp;

using MailKit.Security;

using MimeKit;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

using TNI.Application.Abstractions.Email;

namespace TNI.Infrastructure.Services.Email;

public sealed class MailKitEmailSender : IEmailSender

{

    private readonly IConfiguration _configuration;
    private readonly ILogger<MailKitEmailSender> _logger;

    public MailKitEmailSender(IConfiguration configuration, ILogger<MailKitEmailSender> logger)
    {
        _configuration = configuration;
        _logger = logger;
    }

    public async Task SendVerificationEmailAsync(

        string recipient,

        string verificationUrl,

        CancellationToken cancellationToken)

    {

        var senderEmail =
            _configuration["EmailSettings:SenderEmail"] ?? string.Empty;

        var password =
            _configuration["EmailSettings:Password"] ?? string.Empty;

        var host =
            _configuration["EmailSettings:SmtpServer"] ?? string.Empty;

        var port = _configuration.GetValue<int>("EmailSettings:SmtpPort");

        var senderName = _configuration["EmailSettings:SenderName"];

        var useStartTls = _configuration.GetValue<bool>(
            "EmailSettings:UseStartTLS");

        var missingSettings = new List<string>();

        if (string.IsNullOrWhiteSpace(senderEmail))
        {
            missingSettings.Add("EmailSettings:SenderEmail");
        }

        if (string.IsNullOrWhiteSpace(password))
        {
            missingSettings.Add("EmailSettings:Password");
        }

        if (string.IsNullOrWhiteSpace(host))
        {
            missingSettings.Add("EmailSettings:SmtpServer");
        }

        if (port is < 1 or > 65535)
        {
            missingSettings.Add("EmailSettings:SmtpPort");
        }

        if (missingSettings.Count > 0)
        {
            _logger.LogError("SMTP configuration validation failed. MissingOrInvalidKeys={MissingOrInvalidKeys}",
                string.Join(",", missingSettings));
            throw new InvalidOperationException(
                $"Email settings are incomplete or invalid: {string.Join(", ", missingSettings)}.");
        }
        _logger.LogInformation("SMTP configuration validated. HostConfigured={HostConfigured} Port={Port} SenderConfigured={SenderConfigured} StartTlsEnabled={StartTlsEnabled}",
            !string.IsNullOrWhiteSpace(host), port, !string.IsNullOrWhiteSpace(senderEmail), useStartTls);

        var message = new MimeMessage();

        message.From.Add(new MailboxAddress(senderName, senderEmail));

        message.To.Add(MailboxAddress.Parse(recipient));

        message.Subject = "Verify your TNI Intelligence account";

        message.Body = new BodyBuilder

        {

            HtmlBody = $"""
                <h2>Welcome to TNI Intelligence</h2>
                <p>Please verify your company email address.</p>
                <p>
                <a href="{System.Net.WebUtility.HtmlEncode(verificationUrl)}">
                                        Verify Email Address
                </a>
                </p>
                <p>This verification link expires in 15 minutes.</p>
                """

        }.ToMessageBody();

        using var client = new SmtpClient();
        _logger.LogInformation("SMTP connect starting. HostConfigured={HostConfigured} Port={Port}", !string.IsNullOrWhiteSpace(host), port);
        await client.ConnectAsync(

            host,

            port,

            useStartTls
                ? SecureSocketOptions.StartTls
                : SecureSocketOptions.None,

            cancellationToken);

        _logger.LogInformation("SMTP connected. Stage=Authenticate");
        await client.AuthenticateAsync(senderEmail, password, cancellationToken);
        _logger.LogInformation("SMTP authentication succeeded. Stage=Send");

        await client.SendAsync(
            FormatOptions.Default,
            new SmtpSendRequest(message),
            cancellationToken);

        _logger.LogInformation("SMTP server accepted verification message. Stage=Disconnect");
        await client.DisconnectAsync(true, cancellationToken);

    }


    public async Task SendPasswordResetEmailAsync(
        string recipient,
        string resetUrl,
        CancellationToken cancellationToken)
    {
        var senderEmail = _configuration["EmailSettings:SenderEmail"] ?? string.Empty;
        var password = _configuration["EmailSettings:Password"] ?? string.Empty;
        var host = _configuration["EmailSettings:SmtpServer"] ?? string.Empty;
        var port = _configuration.GetValue<int>("EmailSettings:SmtpPort");
        var senderName = _configuration["EmailSettings:SenderName"];
        var useStartTls = _configuration.GetValue<bool>("EmailSettings:UseStartTLS");
        var missingSettings = new List<string>();
        if (string.IsNullOrWhiteSpace(senderEmail)) missingSettings.Add("EmailSettings:SenderEmail");
        if (string.IsNullOrWhiteSpace(password)) missingSettings.Add("EmailSettings:Password");
        if (string.IsNullOrWhiteSpace(host)) missingSettings.Add("EmailSettings:SmtpServer");
        if (port is < 1 or > 65535) missingSettings.Add("EmailSettings:SmtpPort");
        if (missingSettings.Count > 0)
        {
            _logger.LogError("SMTP configuration validation failed. MissingOrInvalidKeys={MissingOrInvalidKeys}",
                string.Join(",", missingSettings));
            throw new InvalidOperationException(
                $"Email settings are incomplete or invalid: {string.Join(", ", missingSettings)}.");
        }
        _logger.LogInformation("SMTP configuration validated. HostConfigured={HostConfigured} Port={Port} SenderConfigured={SenderConfigured} StartTlsEnabled={StartTlsEnabled}",
            !string.IsNullOrWhiteSpace(host), port, !string.IsNullOrWhiteSpace(senderEmail), useStartTls);

        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(senderName, senderEmail));
        message.To.Add(MailboxAddress.Parse(recipient));
        message.Subject = "Reset your TNI Intelligence password";
        message.Body = new BodyBuilder
        {
            HtmlBody = $"<h2>Password reset request</h2><p>Use the secure link below to reset your password.</p><p><a href=\"{System.Net.WebUtility.HtmlEncode(resetUrl)}\">Reset password</a></p><p>This link expires in 15 minutes. If you did not request this, you can ignore this email.</p>"
        }.ToMessageBody();

        using var client = new SmtpClient();
        _logger.LogInformation("SMTP connect starting. HostConfigured={HostConfigured} Port={Port}", !string.IsNullOrWhiteSpace(host), port);
        await client.ConnectAsync(host, port,
            useStartTls ? SecureSocketOptions.StartTls : SecureSocketOptions.None,
            cancellationToken);
        _logger.LogInformation("SMTP connected. Stage=Authenticate");
        await client.AuthenticateAsync(senderEmail, password, cancellationToken);
        _logger.LogInformation("SMTP authentication succeeded. Stage=Send");
        await client.SendAsync(FormatOptions.Default, new SmtpSendRequest(message), cancellationToken);
        _logger.LogInformation("SMTP server accepted password reset message. Stage=Disconnect");
        await client.DisconnectAsync(true, cancellationToken);
    }

}