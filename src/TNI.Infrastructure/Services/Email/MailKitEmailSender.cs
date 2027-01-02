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
    private readonly IEmailTemplateRenderer _templates;

    public MailKitEmailSender(IConfiguration configuration, ILogger<MailKitEmailSender> logger,
        IEmailTemplateRenderer? templates = null)
    {
        _configuration = configuration;
        _logger = logger;
        _templates = templates ?? new EmailTemplateRenderer(configuration);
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

        using var message = new MimeMessage();

        message.From.Add(new MailboxAddress(senderName, senderEmail));

        message.To.Add(MailboxAddress.Parse(recipient));

        message.Subject = "Verify your TNI Intelligence account";

        var rendered = _templates.RenderAction("Verify your email address",
            "Welcome to TNI Intelligence. Please verify your company email address to activate your account.",
            "Verify Email Address", verificationUrl,
            "This verification link expires in 15 minutes. If you did not create this account, you can ignore this email.");
        message.Body = BuildBody(rendered);

        using var client = new SmtpClient();
        _logger.LogInformation("SMTP connect starting. HostConfigured={HostConfigured} Port={Port}", !string.IsNullOrWhiteSpace(host), port);
        await client.ConnectAsync(

            host,

            port,

            useStartTls
                ? SecureSocketOptions.StartTls
                : SecureSocketOptions.StartTlsWhenAvailable,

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

        using var message = new MimeMessage();
        message.From.Add(new MailboxAddress(senderName, senderEmail));
        message.To.Add(MailboxAddress.Parse(recipient));
        message.Subject = "Reset your TNI Intelligence password";
        var rendered = _templates.RenderAction("Reset your password",
            "We received a request to reset your TNI Intelligence password.",
            "Reset Password", resetUrl,
            "This link expires in 15 minutes. If you did not request this, you can ignore this email and your password will remain unchanged.");
        message.Body = BuildBody(rendered);

        using var client = new SmtpClient();
        _logger.LogInformation("SMTP connect starting. HostConfigured={HostConfigured} Port={Port}", !string.IsNullOrWhiteSpace(host), port);
        await client.ConnectAsync(host, port,
            useStartTls ? SecureSocketOptions.StartTls : SecureSocketOptions.StartTlsWhenAvailable,
            cancellationToken);
        _logger.LogInformation("SMTP connected. Stage=Authenticate");
        await client.AuthenticateAsync(senderEmail, password, cancellationToken);
        _logger.LogInformation("SMTP authentication succeeded. Stage=Send");
        await client.SendAsync(FormatOptions.Default, new SmtpSendRequest(message), cancellationToken);
        _logger.LogInformation("SMTP server accepted password reset message. Stage=Disconnect");
        await client.DisconnectAsync(true, cancellationToken);
    }



    public Task SendClaimStatusEmailAsync(string recipient, string subject, string heading, string intro,
        IReadOnlyList<string> details, string? actionUrl, CancellationToken cancellationToken) =>
        SendClaimStatusEmailAsync(recipient, null, subject, heading, intro, details, actionUrl,
            null, null, null, cancellationToken);

    public Task SendClaimStatusEmailAsync(string recipient, string? ccRecipient, string subject,
        string heading, string intro, IReadOnlyList<string> details, string? actionUrl,
        string? attachmentFileName, string? attachmentContentType, byte[]? attachmentBytes,
        CancellationToken cancellationToken) =>
        SendClaimStatusEmailAsync(recipient, ccRecipient, subject, heading, intro, details, actionUrl,
            attachmentFileName, attachmentContentType, attachmentBytes, null, null, null, cancellationToken);

    public async Task SendClaimStatusEmailAsync(string recipient, string? ccRecipient, string subject,
        string heading, string intro, IReadOnlyList<string> details, string? actionUrl,
        string? attachmentFileName, string? attachmentContentType, byte[]? attachmentBytes,
        string? replyTo, string? messageId, string? acknowledgementReference,
        CancellationToken cancellationToken)
    {
        var items = string.Join("", details.Select(x =>
            $"<li style=\"margin:0 0 8px\">{System.Net.WebUtility.HtmlEncode(x)}</li>"));
        var cta = string.IsNullOrWhiteSpace(actionUrl) ? string.Empty :
            $"<p style=\"margin:20px 0\"><a href=\"{System.Net.WebUtility.HtmlEncode(actionUrl)}\" style=\"display:inline-block;background-color:#2563eb !important;color:#ffffff !important;text-decoration:none;font-weight:700;padding:13px 22px;border-radius:12px\">View claim in TNI</a></p>";
        var body = $"<h2 style=\"margin:0 0 16px;color:#174f83 !important;font-size:24px;line-height:1.3\">{System.Net.WebUtility.HtmlEncode(heading)}</h2>" +
            $"<p style=\"margin:0 0 16px\">{System.Net.WebUtility.HtmlEncode(intro)}</p><ol style=\"margin:0;padding-left:22px\">{items}</ol>{cta}" +
            "<p style=\"margin:16px 0 0\">Thanking you,<br/><strong>Learning &amp; Development Team</strong><br/><strong>YASH Technologies</strong></p>";
        var plain = $"TNI Intelligence\n\n{heading}\n\n{intro}\n\n" +
            string.Join("\n", details.Select((x, i) => $"{i + 1}. {x}")) +
            (string.IsNullOrWhiteSpace(actionUrl) ? string.Empty : $"\n\nView claim: {actionUrl}") +
            "\n\nLearning & Development Team\nYASH Technologies";
        await SendRenderedAsync(recipient, ccRecipient, subject, (_templates.Wrap(heading, body), plain), "claim status", attachmentFileName, attachmentContentType, attachmentBytes, cancellationToken, replyTo, messageId, acknowledgementReference);
    }

    private async Task SendRenderedAsync(string recipient, string? ccRecipient, string subject,
        (string Html, string Plain) rendered, string kind,
        string? attachmentFileName, string? attachmentContentType, byte[]? attachmentBytes,
        CancellationToken cancellationToken, string? replyTo = null,
        string? messageId = null, string? acknowledgementReference = null)
    {
        var senderEmail = _configuration["EmailSettings:SenderEmail"] ?? string.Empty;
        var password = _configuration["EmailSettings:Password"] ?? string.Empty;
        var host = _configuration["EmailSettings:SmtpServer"] ?? string.Empty;
        var port = _configuration.GetValue<int>("EmailSettings:SmtpPort");
        var senderName = _configuration["EmailSettings:SenderName"];
        var useStartTls = _configuration.GetValue<bool>("EmailSettings:UseStartTLS");
        var missing = new List<string>();
        if (string.IsNullOrWhiteSpace(senderEmail)) missing.Add("EmailSettings:SenderEmail");
        if (string.IsNullOrWhiteSpace(password)) missing.Add("EmailSettings:Password");
        if (string.IsNullOrWhiteSpace(host)) missing.Add("EmailSettings:SmtpServer");
        if (port is < 1 or > 65535) missing.Add("EmailSettings:SmtpPort");
        if (missing.Count > 0)
        {
            _logger.LogError("SMTP configuration validation failed. Kind={Kind} MissingOrInvalidKeys={MissingOrInvalidKeys}", kind, string.Join(",", missing));
            throw new InvalidOperationException($"Email settings are incomplete or invalid: {string.Join(", ", missing)}.");
        }
        using var message = new MimeMessage();
        message.From.Add(new MailboxAddress(senderName, senderEmail));
        message.To.Add(MailboxAddress.Parse(recipient));
        if (!string.IsNullOrWhiteSpace(ccRecipient) &&
            !string.Equals(ccRecipient.Trim(), recipient.Trim(), StringComparison.OrdinalIgnoreCase))
            message.Cc.Add(MailboxAddress.Parse(ccRecipient.Trim()));
        message.Subject = subject;
        if (!string.IsNullOrWhiteSpace(replyTo) && MailboxAddress.TryParse(replyTo.Trim(), out var replyAddress))
            message.ReplyTo.Add(replyAddress);
        if (!string.IsNullOrWhiteSpace(messageId))
            message.MessageId = messageId.Trim().Trim('<', '>');
        if (!string.IsNullOrWhiteSpace(acknowledgementReference))
            message.Headers.Add("X-TNI-Sponsorship-Reference", acknowledgementReference.Trim());
        message.Body = BuildBody(rendered, attachmentFileName, attachmentContentType, attachmentBytes);
        using var client = new SmtpClient { Timeout = 30000 };
        var domain = recipient[(recipient.LastIndexOf('@') + 1)..];
        _logger.LogInformation("SMTP send starting. Kind={Kind} RecipientDomain={RecipientDomain} Port={Port} StartTlsEnabled={StartTlsEnabled}", kind, domain, port, useStartTls);
        await client.ConnectAsync(host, port, useStartTls ? SecureSocketOptions.StartTls : SecureSocketOptions.StartTlsWhenAvailable, cancellationToken);
        await client.AuthenticateAsync(senderEmail, password, cancellationToken);
        await client.SendAsync(FormatOptions.Default, new SmtpSendRequest(message), cancellationToken);
        _logger.LogInformation("Mail Sent. Kind={Kind} RecipientDomain={RecipientDomain}", kind, domain);
        await client.DisconnectAsync(true, cancellationToken);
    }

    private static MimeEntity BuildBody((string Html, string Plain) rendered,
        string? attachmentFileName = null, string? attachmentContentType = null, byte[]? attachmentBytes = null)
    {
        var builder = new BodyBuilder { HtmlBody = rendered.Html, TextBody = rendered.Plain };
        EmailBranding.AddLinkedLogos(builder);
        if (attachmentBytes is { Length: > 0 } && !string.IsNullOrWhiteSpace(attachmentFileName))
        {
            var attachment = builder.Attachments.Add(attachmentFileName, attachmentBytes,
                ContentType.Parse(string.IsNullOrWhiteSpace(attachmentContentType)
                    ? "application/octet-stream" : attachmentContentType));
            attachment.ContentDisposition = new ContentDisposition(ContentDisposition.Attachment)
                { FileName = attachmentFileName };
        }
        return builder.ToMessageBody();
    }
}
