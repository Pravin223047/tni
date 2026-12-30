using TNI.Domain.Enums;

namespace TNI.Domain.Entities;

/// <summary>Durable outbox item for report generation followed by email dispatch.</summary>
public sealed class TniReportDispatchJob
{
    public Guid Id { get; private set; }
    public Guid AssessmentId { get; private set; }
    public Guid ApplicationId { get; private set; }
    public TniReportDispatchStatus Status { get; private set; }
    public int AttemptCount { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }
    public DateTime NextAttemptAtUtc { get; private set; }
    public DateTime? CompletedAtUtc { get; private set; }
    public string? LastErrorCode { get; private set; }

    private TniReportDispatchJob() { }

    public void Requeue(DateTime nowUtc)
    {
        if (Status == TniReportDispatchStatus.Processing)
            throw new InvalidOperationException("A processing dispatch job cannot be requeued.");
        Status = TniReportDispatchStatus.Pending;
        AttemptCount = 0;
        NextAttemptAtUtc = nowUtc;
        CompletedAtUtc = null;
        LastErrorCode = null;
        UpdatedAtUtc = nowUtc;
    }

    public static TniReportDispatchJob Create(Guid assessmentId, Guid applicationId)
    {
        if (assessmentId == Guid.Empty) throw new ArgumentException("Assessment ID is required.", nameof(assessmentId));
        if (applicationId == Guid.Empty) throw new ArgumentException("Application ID is required.", nameof(applicationId));
        var now = DateTime.UtcNow;
        return new()
        {
            Id = Guid.NewGuid(), AssessmentId = assessmentId, ApplicationId = applicationId,
            Status = TniReportDispatchStatus.Pending, AttemptCount = 0,
            CreatedAtUtc = now, UpdatedAtUtc = now, NextAttemptAtUtc = now
        };
    }
}
