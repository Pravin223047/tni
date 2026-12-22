namespace TNI.Domain.Entities;

public sealed class TniFinalDecisionJob
{
    public Guid Id { get; private set; }
    public Guid ApplicationId { get; private set; }
    public string DecisionType { get; private set; } = string.Empty;
    public string Status { get; private set; } = "Pending";
    public int AttemptCount { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime? CompletedAtUtc { get; private set; }
    private TniFinalDecisionJob() { }
    public static TniFinalDecisionJob Create(Guid appId, string decision) =>
        new() { Id = Guid.NewGuid(), ApplicationId = appId, DecisionType = decision, CreatedAtUtc = DateTime.UtcNow };
}
