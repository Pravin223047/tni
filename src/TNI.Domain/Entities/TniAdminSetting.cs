namespace TNI.Domain.Entities;

public sealed class TniAdminSetting
{
    public string Key { get; private set; } = string.Empty;
    public string Value { get; private set; } = string.Empty;
    public DateTime UpdatedAtUtc { get; private set; }
    public string UpdatedByEmail { get; private set; } = string.Empty;
    private TniAdminSetting() { }
    public static TniAdminSetting Create(string key, string value, string by) =>
        new() { Key = key.Trim(), Value = value ?? "", UpdatedAtUtc = DateTime.UtcNow, UpdatedByEmail = by };
    public void Update(string value, string by)
    { Value = value ?? ""; UpdatedAtUtc = DateTime.UtcNow; UpdatedByEmail = by; }
}

public sealed class TniAdminAuditLog
{
    public Guid Id { get; private set; }
    public string Action { get; private set; } = string.Empty;
    public string Details { get; private set; } = string.Empty;
    public string ActorEmail { get; private set; } = string.Empty;
    public DateTime OccurredAtUtc { get; private set; }
    private TniAdminAuditLog() { }
    public static TniAdminAuditLog Create(string action, string details, string actor) =>
        new() { Id = Guid.NewGuid(), Action = action, Details = details.Length > 1000 ? details[..1000] : details,
            ActorEmail = actor, OccurredAtUtc = DateTime.UtcNow };
}
