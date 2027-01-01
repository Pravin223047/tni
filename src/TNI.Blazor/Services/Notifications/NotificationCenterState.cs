namespace TNI.Blazor.Services.Notifications;

/// <summary>
/// Circuit-scoped notification cache. Employee and Admin layouts each
/// mount their own notification centre; without this, switching layouts
/// (or remounting the header) re-ran the full API load and the bell sat
/// blank/loading again. The last loaded list and counts are restored
/// instantly and refreshed in the background only when stale.
/// </summary>
public sealed class NotificationCenterState
{
    public sealed record Item(
        string Key, string Category, string Title, string Detail, string Href,
        string Severity, DateTime OccurredAtUtc, bool IsRead);

    public List<Item> Items { get; set; } = [];
    public int Unread { get; set; }
    public int Total { get; set; }
    public bool Loaded { get; set; }
    public DateTime LastLoadedUtc { get; set; } = DateTime.MinValue;
    public Task? LoadTask { get; set; }
    // Shared across Employee/Admin centres: a load started by one
    // layout before Mark read/dismiss in the other must not apply
    // its pre-mutation snapshot and auto-change the badge back.
    public int MutationVersion { get; set; }
    public event Action? Changed;
    public void NotifyChanged() => Changed?.Invoke();

    public bool IsFresh => Loaded && DateTime.UtcNow - LastLoadedUtc < TimeSpan.FromSeconds(15);
}
