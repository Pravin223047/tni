namespace TNI.Domain.Entities;

public sealed class TniApplicationWorkflowEvent
{
    public Guid Id { get; private set; }
    public Guid ApplicationId { get; private set; }
    public string EventType { get; private set; } = string.Empty;
    public string FromStatus { get; private set; } = string.Empty;
    public string ToStatus { get; private set; } = string.Empty;
    public Guid? ActorUserId { get; private set; }
    public string ActorRole { get; private set; } = string.Empty;
    public string? Remarks { get; private set; }
    public string CorrelationId { get; private set; } = string.Empty;
    public DateTime OccurredAtUtc { get; private set; }
    private TniApplicationWorkflowEvent() { }
    public static TniApplicationWorkflowEvent Create(Guid appId, string eventType, string from, string to,
        Guid? actorId, string actorRole, string? remarks, string correlationId)
    {
        if (appId == Guid.Empty || string.IsNullOrWhiteSpace(eventType) || string.IsNullOrWhiteSpace(to))
            throw new ArgumentException("Workflow event identifiers and type are required.");
        return new() { Id = Guid.NewGuid(), ApplicationId = appId, EventType = eventType.Trim(),
            FromStatus = from ?? "", ToStatus = to.Trim(), ActorUserId = actorId,
            ActorRole = actorRole ?? "System", Remarks = string.IsNullOrWhiteSpace(remarks) ? null : remarks.Trim(),
            CorrelationId = correlationId ?? "", OccurredAtUtc = DateTime.UtcNow };
    }

    public static TniApplicationWorkflowEvent CreateSystemProcessingEvent(
        Guid appId, string eventType, string from, string to, string correlationId, string? details = null)
    {
        if (string.IsNullOrWhiteSpace(correlationId))
            throw new ArgumentException("A correlation ID is required for system processing events.", nameof(correlationId));
        return Create(appId, eventType, from, to, null, "System", details, correlationId);
    }
}
