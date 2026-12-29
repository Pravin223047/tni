namespace TNI.Domain.Entities;

public enum TniProcessingJobStatus { Pending = 0, Processing = 1, RetryScheduled = 2, Completed = 3, Failed = 4 }

/// <summary>Durable, idempotent processing request for one application submission cycle.</summary>
public sealed class TniApplicationProcessingJob
{
    public Guid Id { get; private set; }
    public Guid ApplicationId { get; private set; }
    public string IdempotencyKey { get; private set; } = string.Empty;
    public TniProcessingJobStatus Status { get; private set; }
    public int AttemptCount { get; private set; }
    public int MaxAttempts { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }
    public DateTime NextAttemptAtUtc { get; private set; }
    public DateTime? LeaseExpiresAtUtc { get; private set; }
    public Guid? LeaseToken { get; private set; }
    public DateTime? CompletedAtUtc { get; private set; }
    public string? LastErrorCode { get; private set; }
    public int ProgressPercent { get; private set; }
    public string ProgressStage { get; private set; } = "Queued";
    public string? ProgressMessage { get; private set; }

    private TniApplicationProcessingJob() { }

    public static TniApplicationProcessingJob Create(Guid applicationId, string idempotencyKey, int maxAttempts = 5)
    {
        if (applicationId == Guid.Empty) throw new ArgumentException("Application ID is required.", nameof(applicationId));
        if (string.IsNullOrWhiteSpace(idempotencyKey)) throw new ArgumentException("Idempotency key is required.", nameof(idempotencyKey));
        if (idempotencyKey.Length > 120) throw new ArgumentOutOfRangeException(nameof(idempotencyKey));
        if (maxAttempts < 1) throw new ArgumentOutOfRangeException(nameof(maxAttempts));
        var now = DateTime.UtcNow;
        return new() { Id = Guid.NewGuid(), ApplicationId = applicationId, IdempotencyKey = idempotencyKey,
            Status = TniProcessingJobStatus.Pending, MaxAttempts = maxAttempts, CreatedAtUtc = now,
            UpdatedAtUtc = now, NextAttemptAtUtc = now };
    }
}
