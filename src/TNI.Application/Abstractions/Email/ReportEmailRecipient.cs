namespace TNI.Application.Abstractions.Email;

public sealed record ReportEmailRecipient(Guid UserId, string? Email, bool IsEligible);
