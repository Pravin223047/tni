using System.Threading.Channels;

namespace TNI.API.Infrastructure;

// Training submit/decision previously awaited SMTP inline in the
// request: the 30s SMTP timeout matched the Blazor HttpClient
// timeout, so a slow mail server cancelled the submit response
// (502 at the tunnel) even though the application had saved and
// AI analysis had completed. Queue the mail like authentication
// email so submit returns as soon as the workflow state is saved.
public sealed record TrainingEmailMessage(
    string Recipient,
    string Subject,
    string Heading,
    string Intro,
    IReadOnlyList<string> Details,
    string? ActionUrl,
    string ApplicationNumber,
    string? CcRecipient = null,
    string? AttachmentFileName = null,
    string? AttachmentContentType = null,
    byte[]? AttachmentBytes = null,
    Guid JobId = default,
    string? ReplyTo = null,
    string? MessageId = null,
    string? AcknowledgementReference = null);

public sealed class TrainingEmailDeliveryQueue
{
    private readonly Channel<TrainingEmailMessage> _channel =
        Channel.CreateBounded<TrainingEmailMessage>(new BoundedChannelOptions(500)
        { FullMode = BoundedChannelFullMode.Wait, SingleReader = true, SingleWriter = false });

    public bool TryEnqueue(TrainingEmailMessage message) => _channel.Writer.TryWrite(message);
    public IAsyncEnumerable<TrainingEmailMessage> ReadAllAsync(CancellationToken token) =>
        _channel.Reader.ReadAllAsync(token);
}
