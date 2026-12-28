using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Configuration;
using MimeKit;
using TNI.Application.Abstractions.Email;

namespace TNI.Infrastructure.Services.Email;

/// <summary>Attachment-capable sender separate from verification-only IEmailSender.</summary>
public sealed class MailKitReportEmailSender(IConfiguration configuration) : IReportEmailSender
{
    public async Task SendReportAsync(ReportEmailMessage message, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (string.IsNullOrWhiteSpace(message.Recipient) ||
            string.IsNullOrWhiteSpace(message.AttachmentFileName) ||
            message.AttachmentBytes.Length == 0)
            throw new ArgumentException("Report email message is incomplete.", nameof(message));

        var host = Required("EmailSettings:SmtpServer");
        var senderEmail = Required("EmailSettings:SenderEmail");
        var password = Required("EmailSettings:Password");
        var port = configuration.GetValue<int>("EmailSettings:SmtpPort");
        if (port is < 1 or > 65535) throw new InvalidOperationException("EmailSettings:SmtpPort is invalid.");

        var senderName = configuration["EmailSettings:SenderName"] ?? "TNI Intelligence";
        var startTls = configuration.GetValue("EmailSettings:UseStartTLS", true);

        var mime = new MimeMessage
        {
            MessageId = message.MessageId,
            Subject = message.Subject
        };
        mime.From.Add(new MailboxAddress(senderName, senderEmail));
        mime.To.Add(MailboxAddress.Parse(message.Recipient));

        var builder = new BodyBuilder { HtmlBody = message.HtmlBody, TextBody = message.PlainTextBody };
        using (var logoStream = typeof(MailKitReportEmailSender).Assembly.GetManifestResourceStream("TNI.Infrastructure.Assets.yash-logo.jpg"))
        {
            if (logoStream is not null)
            {
                var resource = builder.LinkedResources.Add("yash-logo.jpg", logoStream);
                resource.ContentId = "yash-logo";
            }
        }
        var attachment = builder.Attachments.Add(
            message.AttachmentFileName,
            message.AttachmentBytes,
            ContentType.Parse(message.AttachmentContentType));
        attachment.ContentDisposition = new ContentDisposition(ContentDisposition.Attachment)
            { FileName = message.AttachmentFileName };
        mime.Body = builder.ToMessageBody();

        using var client = new SmtpClient();
        await client.ConnectAsync(host, port,
            startTls ? SecureSocketOptions.StartTls : SecureSocketOptions.None, ct);
        try
        {
            await client.AuthenticateAsync(senderEmail, password, ct);
        }
        catch (SmtpProtocolException ex)
        {
            throw new InvalidOperationException("SmtpAuthenticationFailed", ex);
        }
        await client.SendAsync(
            FormatOptions.Default,
            new SmtpSendRequest(mime),
            ct);
        await client.DisconnectAsync(true, ct);
    }

    private string Required(string key)
    {
        var value = configuration[key];
        return string.IsNullOrWhiteSpace(value)
            ? throw new InvalidOperationException($"Missing email setting: {key}")
            : value;
    }
}
