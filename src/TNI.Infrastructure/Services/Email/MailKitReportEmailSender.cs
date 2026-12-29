using MailKit.Net.Smtp;
using MailKit.Security;
using System.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using MimeKit;
using TNI.Application.Abstractions.Email;

namespace TNI.Infrastructure.Services.Email;

/// <summary>Attachment-capable sender separate from verification-only IEmailSender.</summary>
public sealed class MailKitReportEmailSender(
    IConfiguration configuration,
    ILogger<MailKitReportEmailSender>? logger = null) : IReportEmailSender
{
    private readonly ILogger<MailKitReportEmailSender> _logger =
        logger ?? NullLogger<MailKitReportEmailSender>.Instance;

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

        using var mime = new MimeMessage
        {
            MessageId = message.MessageId,
            Subject = message.Subject
        };
        mime.From.Add(new MailboxAddress(senderName, senderEmail));
        mime.To.Add(MailboxAddress.Parse(message.Recipient));

        var builder = new BodyBuilder { HtmlBody = message.HtmlBody, TextBody = message.PlainTextBody };
        EmailBranding.AddLinkedLogos(builder);
        var attachment = builder.Attachments.Add(
            message.AttachmentFileName,
            message.AttachmentBytes,
            ContentType.Parse(message.AttachmentContentType));
        attachment.ContentDisposition = new ContentDisposition(ContentDisposition.Attachment)
            { FileName = message.AttachmentFileName };
        mime.Body = builder.ToMessageBody();

        var recipientDomain = message.Recipient[(message.Recipient.LastIndexOf('@') + 1)..];
        var stopwatch = Stopwatch.StartNew();
        using var client = new SmtpClient { Timeout = 30_000 };
        try
        {
            _logger.LogInformation(
                "Claim mail SMTP send starting. ReportType={ReportType} RecipientDomain={RecipientDomain} SmtpHost={SmtpHost} SmtpPort={SmtpPort} StartTls={StartTls} AttachmentBytes={AttachmentBytes}",
                message.ReportType, recipientDomain, host, port, startTls, message.AttachmentBytes.Length);
            await client.ConnectAsync(host, port,
                startTls ? SecureSocketOptions.StartTls : SecureSocketOptions.StartTlsWhenAvailable, ct);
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
            _logger.LogInformation(
                "Claim mail SMTP send accepted. ReportType={ReportType} RecipientDomain={RecipientDomain} DurationMs={DurationMs}",
                message.ReportType, recipientDomain, stopwatch.ElapsedMilliseconds);
        }
        catch (TimeoutException ex)
        {
            _logger.LogError(ex,
                "Claim mail SMTP send timed out. ReportType={ReportType} RecipientDomain={RecipientDomain} SmtpHost={SmtpHost} SmtpPort={SmtpPort} DurationMs={DurationMs} ErrorCode={ErrorCode}",
                message.ReportType, recipientDomain, host, port, stopwatch.ElapsedMilliseconds, "SmtpTimeout");
            throw new InvalidOperationException("SmtpTimeout", ex);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            _logger.LogWarning(
                "Claim mail SMTP send cancelled. ReportType={ReportType} RecipientDomain={RecipientDomain} DurationMs={DurationMs}",
                message.ReportType, recipientDomain, stopwatch.ElapsedMilliseconds);
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex,
                "Claim mail SMTP send failed. ReportType={ReportType} RecipientDomain={RecipientDomain} SmtpHost={SmtpHost} SmtpPort={SmtpPort} DurationMs={DurationMs} ExceptionType={ExceptionType}",
                message.ReportType, recipientDomain, host, port, stopwatch.ElapsedMilliseconds, ex.GetType().Name);
            throw;
        }
    }

    private string Required(string key)
    {
        var value = configuration[key];
        return string.IsNullOrWhiteSpace(value)
            ? throw new InvalidOperationException($"Missing email setting: {key}")
            : value;
    }
}
