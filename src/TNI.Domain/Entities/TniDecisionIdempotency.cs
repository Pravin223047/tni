namespace TNI.Domain.Entities;

public sealed class TniDecisionIdempotency
{
    public Guid Id { get; private set; }
    public Guid ApplicationId { get; private set; }
    public Guid IdempotencyKey { get; private set; }
    public string RequestHash { get; private set; } = string.Empty;
    public int HttpStatusCode { get; private set; }
    public string ResponseJson { get; private set; } = "{}";
    public DateTime CreatedAtUtc { get; private set; }
    private TniDecisionIdempotency() { }
    public static TniDecisionIdempotency Create(Guid appId, Guid key, string hash, int status, string response) =>
        new() { Id = Guid.NewGuid(), ApplicationId = appId, IdempotencyKey = key,
            RequestHash = hash, HttpStatusCode = status, ResponseJson = response, CreatedAtUtc = DateTime.UtcNow };
}
