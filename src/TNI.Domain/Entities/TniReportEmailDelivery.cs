using TNI.Domain.Enums;

namespace TNI.Domain.Entities;

/// <summary>Durable outbox state for one report sent to one email address.</summary>
public sealed class TniReportEmailDelivery
{
    public Guid Id { get; private set; }
    public Guid ReportId { get; private set; }
    public Guid? RecipientUserId { get; private set; }
    public string RecipientEmail { get; private set; } = string.Empty;
    public TniReportType ReportType { get; private set; }
    public TniReportEmailDeliveryStatus Status { get; private set; }
    public int AttemptCount { get; private set; }
    public string MessageId { get; private set; } = string.Empty;
    public string? LastErrorCode { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }
    public DateTime? SentAtUtc { get; private set; }

    private TniReportEmailDelivery() { }

    public static TniReportEmailDelivery Create(Guid reportId, Guid? recipientUserId, string recipientEmail, TniReportType reportType)
    {
        if (reportId == Guid.Empty) throw new ArgumentException("Report ID is required.", nameof(reportId));
        if (recipientUserId == Guid.Empty) throw new ArgumentException("Recipient user ID cannot be empty.", nameof(recipientUserId));
        if (string.IsNullOrWhiteSpace(recipientEmail)) throw new ArgumentException("Recipient email is required.", nameof(recipientEmail));
        if (recipientEmail.Length > 256) throw new ArgumentOutOfRangeException(nameof(recipientEmail));
        if (!Enum.IsDefined(reportType)) throw new ArgumentOutOfRangeException(nameof(reportType));

        var id = Guid.NewGuid();
        var now = DateTime.UtcNow;
        return new TniReportEmailDelivery
        {
            Id = id,
            ReportId = reportId,
            RecipientUserId = recipientUserId,
            RecipientEmail = recipientEmail.Trim().ToLowerInvariant(),
            ReportType = reportType,
            Status = TniReportEmailDeliveryStatus.Pending,
            MessageId = $"<tni-report-{id:N}@tni.local>",
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
    }
}
