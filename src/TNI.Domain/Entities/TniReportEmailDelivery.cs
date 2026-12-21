using TNI.Domain.Enums;

namespace TNI.Domain.Entities;

/// <summary>
/// Durable outbox state for one report sent to one authorized user.
/// Email addresses and message bodies are deliberately not persisted.
/// </summary>
public sealed class TniReportEmailDelivery
{
    public Guid Id { get; private set; }
    public Guid ReportId { get; private set; }
    public Guid RecipientUserId { get; private set; }
    public TniReportType ReportType { get; private set; }
    public TniReportEmailDeliveryStatus Status { get; private set; }
    public int AttemptCount { get; private set; }
    public string MessageId { get; private set; } = string.Empty;
    public string? LastErrorCode { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }
    public DateTime? SentAtUtc { get; private set; }

    private TniReportEmailDelivery() { }

    public static TniReportEmailDelivery Create(Guid reportId, Guid recipientUserId, TniReportType reportType)
    {
        if (reportId == Guid.Empty) throw new ArgumentException("Report ID is required.", nameof(reportId));
        if (recipientUserId == Guid.Empty) throw new ArgumentException("Recipient user ID is required.", nameof(recipientUserId));
        if (!Enum.IsDefined(reportType)) throw new ArgumentOutOfRangeException(nameof(reportType));

        var id = Guid.NewGuid();
        var now = DateTime.UtcNow;
        return new TniReportEmailDelivery
        {
            Id = id,
            ReportId = reportId,
            RecipientUserId = recipientUserId,
            ReportType = reportType,
            Status = TniReportEmailDeliveryStatus.Pending,
            MessageId = $"<tni-report-{id:N}@tni.local>",
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
    }
}
