namespace TNI.Application.Abstractions.Email;

public sealed record FinalDecisionEmailMessage(
    string Recipient,
    string Subject,
    string HtmlBody,
    string PlainTextBody,
    string MessageId,
    string? AttachmentFileName = null,
    string? AttachmentContentType = null,
    byte[]? AttachmentBytes = null,
    string? AttachmentSha256 = null);
