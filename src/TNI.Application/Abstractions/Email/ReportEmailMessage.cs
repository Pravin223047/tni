
using TNI.Domain.Enums;

namespace TNI.Application.Abstractions.Email;

public sealed record ReportEmailMessage(
    string Recipient,
    string Subject,
    string HtmlBody,
    string AttachmentFileName,
    string AttachmentContentType,
    byte[] AttachmentBytes,
    string AttachmentSha256,
    string MessageId,
    TniReportType ReportType,
    string? PlainTextBody = null);
