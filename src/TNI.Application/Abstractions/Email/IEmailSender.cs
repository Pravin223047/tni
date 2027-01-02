namespace TNI.Application.Abstractions.Email;

public interface IEmailSender
{
    Task SendVerificationEmailAsync(string recipient, string verificationUrl, CancellationToken cancellationToken);
    Task SendPasswordResetEmailAsync(string recipient, string resetUrl, CancellationToken cancellationToken);
    Task SendClaimStatusEmailAsync(string recipient, string subject, string heading, string intro,
        IReadOnlyList<string> details, string? actionUrl, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Claim status email is not supported by this sender.");
    Task SendClaimStatusEmailAsync(string recipient, string? ccRecipient, string subject, string heading,
        string intro, IReadOnlyList<string> details, string? actionUrl,
        string? attachmentFileName, string? attachmentContentType, byte[]? attachmentBytes,
        CancellationToken cancellationToken) =>
        SendClaimStatusEmailAsync(recipient, subject, heading, intro, details, actionUrl, cancellationToken);
    Task SendClaimStatusEmailAsync(string recipient, string? ccRecipient, string subject, string heading,
        string intro, IReadOnlyList<string> details, string? actionUrl,
        string? attachmentFileName, string? attachmentContentType, byte[]? attachmentBytes,
        string? replyTo, string? messageId, string? acknowledgementReference,
        CancellationToken cancellationToken) =>
        SendClaimStatusEmailAsync(recipient, ccRecipient, subject, heading, intro, details, actionUrl,
            attachmentFileName, attachmentContentType, attachmentBytes, cancellationToken);
}
