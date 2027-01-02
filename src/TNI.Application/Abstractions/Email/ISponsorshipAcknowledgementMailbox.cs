namespace TNI.Application.Abstractions.Email;

public sealed record SponsorshipAcknowledgementEmail(
    string MessageId,
    string FromEmail,
    string Subject,
    string Body,
    DateTime ReceivedAtUtc,
    string? InReplyTo);

/// <summary>Reads replies from the monitored acknowledgement mailbox.
/// Implementations must not delete mail; marking a matched message read
/// is the only permitted mailbox mutation.</summary>
public interface ISponsorshipAcknowledgementMailbox
{
    bool IsConfigured { get; }
    Task<IReadOnlyList<SponsorshipAcknowledgementEmail>> ReadUnreadAsync(
        CancellationToken cancellationToken = default);
    Task MarkReadAsync(string messageId, CancellationToken cancellationToken = default);
}
