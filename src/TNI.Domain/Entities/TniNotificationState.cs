namespace TNI.Domain.Entities;

/// <summary>Per-user read/dismissed state for a derived notification.
/// Notifications themselves are derived from live application data
/// (workflow events, HR queue, Admin alerts) so they can never go stale;
/// only the user's read/dismiss choice is stored, keyed by the stable
/// notification key.</summary>
public sealed class TniNotificationState
{
    public Guid Id { get; private set; }
    public Guid UserId { get; private set; }
    public string NotificationKey { get; private set; } = string.Empty;
    public bool IsRead { get; private set; }
    public bool IsDismissed { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }

    private TniNotificationState() { }

    public static TniNotificationState Create(Guid userId, string notificationKey) => new()
    {
        Id = Guid.NewGuid(),
        UserId = userId,
        NotificationKey = notificationKey.Trim(),
        UpdatedAtUtc = DateTime.UtcNow
    };

    public void SetRead(bool read)
    {
        IsRead = read;
        if (read) IsDismissed = false;
        UpdatedAtUtc = DateTime.UtcNow;
    }

    public void Dismiss()
    {
        IsDismissed = true;
        IsRead = true;
        UpdatedAtUtc = DateTime.UtcNow;
    }
}
