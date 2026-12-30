namespace TNI.Domain.Entities;

public sealed class TniFinalDecisionJob
{
    public Guid Id { get; private set; }
    public Guid ApplicationId { get; private set; }
    public string DecisionType { get; private set; } = string.Empty;
    public string Status { get; private set; } = "Pending";
    public int AttemptCount { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime? StartedAtUtc { get; private set; }
    public DateTime? NextAttemptAtUtc { get; private set; }
    public DateTime? CompletedAtUtc { get; private set; }
    public string? LastErrorCode { get; private set; }
    public string MessageId { get; private set; } = string.Empty;

    private TniFinalDecisionJob() { }

    public static TniFinalDecisionJob Create(Guid appId, string decision)
    {
        if (appId == Guid.Empty) throw new ArgumentException("Application ID is required.", nameof(appId));
        if (string.IsNullOrWhiteSpace(decision)) throw new ArgumentException("Decision type is required.", nameof(decision));
        var id = Guid.NewGuid();
        return new()
        {
            Id = id,
            ApplicationId = appId,
            DecisionType = decision.Trim(),
            Status = "Pending",
            CreatedAtUtc = DateTime.UtcNow,
            MessageId = $"<tni-final-decision-{id:N}@tni-intelligence>"
        };
    }

    public void Requeue(DateTime nowUtc)
    {
        if (Status == "Processing")
            throw new InvalidOperationException("A processing final-decision job cannot be requeued.");
        Status = "Pending";
        AttemptCount = 0;
        StartedAtUtc = null;
        NextAttemptAtUtc = nowUtc;
        CompletedAtUtc = null;
        LastErrorCode = null;
    }

    public void MarkProcessing(DateTime nowUtc)
    {
        if (Status is "Sent" or "Processing") throw new InvalidOperationException("Job is not claimable.");
        Status = "Processing";
        AttemptCount++;
        StartedAtUtc = nowUtc;
        LastErrorCode = null;
    }

    public void MarkSent(DateTime nowUtc)
    {
        if (Status != "Processing") throw new InvalidOperationException("Only processing jobs can be completed.");
        Status = "Sent";
        CompletedAtUtc = nowUtc;
        NextAttemptAtUtc = null;
        LastErrorCode = null;
    }

    public void MarkFailed(string errorCode, DateTime nowUtc, int maxAttempts, TimeSpan retryDelay)
    {
        if (Status != "Processing") throw new InvalidOperationException("Only processing jobs can fail.");
        LastErrorCode = string.IsNullOrWhiteSpace(errorCode) ? "FinalDecisionDispatchFailed" : errorCode[..Math.Min(errorCode.Length, 80)];
        StartedAtUtc = null;
        if (AttemptCount >= maxAttempts)
        {
            Status = "Failed";
            NextAttemptAtUtc = null;
        }
        else
        {
            Status = "Pending";
            NextAttemptAtUtc = nowUtc.Add(retryDelay);
        }
    }
}
