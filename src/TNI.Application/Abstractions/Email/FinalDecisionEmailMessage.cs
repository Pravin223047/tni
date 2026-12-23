namespace TNI.Application.Abstractions.Email;

public sealed record FinalDecisionEmailMessage(
    string Recipient,
    string Subject,
    string HtmlBody,
    string PlainTextBody,
    string MessageId);
