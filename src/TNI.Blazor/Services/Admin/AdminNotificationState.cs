namespace TNI.Blazor.Services.Admin;

/// <summary>
/// Circuit-scoped cache for the Admin bell. The Admin layout remounts when
/// returning from employee/HR pages; without this the badge flashed back to
/// zero (stale/empty) until the dashboard request completed again.
/// </summary>
public sealed class AdminNotificationState
{
    public List<AdminNotificationItem> AdminNotifications { get; set; } = [];
    public List<EmployeeNotificationItem> EmployeeNotifications { get; set; } = [];
    public int Count { get; set; }
    public bool HasLoaded { get; set; }
}

public sealed record AdminNotificationItem(string Label, int Count, string Href);
public sealed record EmployeeNotificationItem(string Label, string Detail, string Href);
