using MailKit;
using MailKit.Net.Imap;
using MailKit.Search;
using MailKit.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using TNI.Application.Abstractions.Email;

namespace TNI.Infrastructure.Services.Email;

/// <summary>
/// IMAP reader for sponsorship acknowledgement replies. It uses the
/// monitored mailbox configured in EmailSettings (secrets supplied by
/// Key Vault/App Configuration), reads only unread recent mail, and
/// never deletes messages.
/// </summary>
public sealed class MailKitSponsorshipAcknowledgementMailbox(
    IConfiguration configuration,
    ILogger<MailKitSponsorshipAcknowledgementMailbox> logger)
    : ISponsorshipAcknowledgementMailbox
{
    private string Host => configuration["EmailSettings:ImapServer"] ?? "imap.gmail.com";
    private int Port => configuration.GetValue("EmailSettings:ImapPort", 993);
    private string Mailbox => configuration["EmailSettings:AcknowledgementMailbox"]
        ?? configuration["EmailSettings:SenderEmail"] ?? "";
    private string Password => configuration["EmailSettings:Password"] ?? "";
    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(Host) && Port is > 0 and <= 65535 &&
        !string.IsNullOrWhiteSpace(Mailbox) && !string.IsNullOrWhiteSpace(Password);

    public async Task<IReadOnlyList<SponsorshipAcknowledgementEmail>> ReadUnreadAsync(
        CancellationToken cancellationToken = default)
    {
        if (!IsConfigured) return [];
        using var client = await ConnectAsync(cancellationToken);
        var inbox = client.Inbox;
        await inbox.OpenAsync(FolderAccess.ReadWrite, cancellationToken);
        var since = DateTime.UtcNow.AddDays(-65);
        var uids = await inbox.SearchAsync(
            SearchQuery.NotSeen.And(SearchQuery.DeliveredAfter(since)), cancellationToken);
        var result = new List<SponsorshipAcknowledgementEmail>();
        foreach (var uid in uids.TakeLast(200))
        {
            var message = await inbox.GetMessageAsync(uid, cancellationToken);
            var from = message.From.Mailboxes.FirstOrDefault()?.Address ?? "";
            if (string.IsNullOrWhiteSpace(from)) continue;
            result.Add(new(
                string.IsNullOrWhiteSpace(message.MessageId) ? $"imap-{uid.Id}" : message.MessageId,
                from,
                message.Subject ?? "",
                message.TextBody ?? message.HtmlBody ?? "",
                message.Date.UtcDateTime,
                message.InReplyTo));
        }
        await client.DisconnectAsync(true, cancellationToken);
        return result;
    }

    public async Task MarkReadAsync(string messageId, CancellationToken cancellationToken = default)
    {
        if (!IsConfigured || string.IsNullOrWhiteSpace(messageId)) return;
        try
        {
            using var client = await ConnectAsync(cancellationToken);
            var inbox = client.Inbox;
            await inbox.OpenAsync(FolderAccess.ReadWrite, cancellationToken);
            var uids = await inbox.SearchAsync(SearchQuery.HeaderContains("Message-ID", messageId), cancellationToken);
            if (uids.Count > 0)
                await inbox.AddFlagsAsync(uids, MessageFlags.Seen, true, cancellationToken);
            await client.DisconnectAsync(true, cancellationToken);
        }
        catch (Exception ex)
        {
            // Activation is already recorded with the Message-ID for
            // deduplication; failing to mark read must not undo it.
            logger.LogWarning(ex, "Could not mark sponsorship acknowledgement email as read.");
        }
    }

    private async Task<ImapClient> ConnectAsync(CancellationToken cancellationToken)
    {
        var client = new ImapClient { Timeout = 30000 };
        var useSsl = configuration.GetValue("EmailSettings:ImapUseSsl", true);
        await client.ConnectAsync(Host, Port,
            useSsl ? SecureSocketOptions.SslOnConnect : SecureSocketOptions.StartTlsWhenAvailable,
            cancellationToken);
        await client.AuthenticateAsync(Mailbox, Password, cancellationToken);
        return client;
    }
}
