using System.Security.Cryptography;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Configuration;
using MimeKit;
using TNI.Application.Abstractions.Email;

namespace TNI.Infrastructure.Services.Email;

public sealed class MailKitFinalDecisionEmailSender(IConfiguration configuration) : IFinalDecisionEmailSender
{
    public async Task SendAsync(FinalDecisionEmailMessage message, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (string.IsNullOrWhiteSpace(message.Recipient) || string.IsNullOrWhiteSpace(message.MessageId))
            throw new ArgumentException("Final decision email recipient and message ID are required.", nameof(message));

        var host = Required("EmailSettings:SmtpServer");
        var senderEmail = Required("EmailSettings:SenderEmail");
        var password = Required("EmailSettings:Password");
        var port = configuration.GetValue<int>("EmailSettings:SmtpPort");
        if (port is < 1 or > 65535) throw new InvalidOperationException("EmailSettings:SmtpPort is invalid.");

        var mime = new MimeMessage { MessageId = message.MessageId, Subject = message.Subject };
        mime.From.Add(new MailboxAddress(configuration["EmailSettings:SenderName"] ?? "TNI Intelligence", senderEmail));
        mime.To.Add(MailboxAddress.Parse(message.Recipient));
        if (message.AttachmentBytes is not { Length: > 0 })
            throw new ArgumentException("Final decision PDF attachment is required.", nameof(message));
        var body = new BodyBuilder { HtmlBody = message.HtmlBody, TextBody = message.PlainTextBody };
        using (var logo = typeof(MailKitFinalDecisionEmailSender).Assembly.GetManifestResourceStream("TNI.Infrastructure.Assets.yash-logo.jpg"))
        {
            if (logo is not null) body.LinkedResources.Add("yash-logo.jpg", logo).ContentId = "yash-logo";
        }
        if (message.AttachmentBytes is { Length: > 0 } attachmentBytes)
        {
            if (string.IsNullOrWhiteSpace(message.AttachmentFileName) ||
                string.IsNullOrWhiteSpace(message.AttachmentContentType))
                throw new ArgumentException("Final decision attachment metadata is incomplete.", nameof(message));
            if (!string.IsNullOrWhiteSpace(message.AttachmentSha256))
            {
                var actualHash = Convert.ToHexString(SHA256.HashData(attachmentBytes));
                if (!string.Equals(actualHash, message.AttachmentSha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Final decision attachment integrity check failed.");
            }
            var attachment = body.Attachments.Add(message.AttachmentFileName, attachmentBytes,
                ContentType.Parse(message.AttachmentContentType));
            attachment.ContentDisposition = new ContentDisposition(ContentDisposition.Attachment)
                { FileName = message.AttachmentFileName };
        }
        mime.Body = body.ToMessageBody();

        using var client = new SmtpClient();
        await client.ConnectAsync(host, port,
            configuration.GetValue("EmailSettings:UseStartTLS", true) ? SecureSocketOptions.StartTls : SecureSocketOptions.None,
            cancellationToken);
        try
        {
            await client.AuthenticateAsync(senderEmail, password, cancellationToken);
            await client.SendAsync(FormatOptions.Default, new SmtpSendRequest(mime), cancellationToken);
        }
        finally
        {
            if (client.IsConnected) await client.DisconnectAsync(true, cancellationToken);
        }
    }

    private string Required(string key) => string.IsNullOrWhiteSpace(configuration[key])
        ? throw new InvalidOperationException($"Missing email setting: {key}")
        : configuration[key]!;
}
