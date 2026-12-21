using TNI.Domain.Enums;

namespace TNI.Domain.Entities;

public sealed class TniReportGeneration
{
    public Guid Id { get; private set; }
    public Guid ApplicationId { get; private set; }
    public Guid AssessmentId { get; private set; }
    public TniReportType ReportType { get; private set; }
    public TniReportGenerationStatus Status { get; private set; }
    public int AttemptCount { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }
    public DateTime? CompletedAtUtc { get; private set; }
    public string? LastErrorCode { get; private set; }
    private TniReportGeneration() { }
    public static TniReportGeneration Create(Guid applicationId, Guid assessmentId, TniReportType reportType)
    {
        if (applicationId == Guid.Empty) throw new ArgumentException("Application ID is required.", nameof(applicationId));
        if (assessmentId == Guid.Empty) throw new ArgumentException("Assessment ID is required.", nameof(assessmentId));
        if (!Enum.IsDefined(reportType)) throw new ArgumentOutOfRangeException(nameof(reportType));
        var now = DateTime.UtcNow;
        return new() { Id = Guid.NewGuid(), ApplicationId = applicationId, AssessmentId = assessmentId, ReportType = reportType, Status = TniReportGenerationStatus.Pending, CreatedAtUtc = now, UpdatedAtUtc = now };
    }
    public void MarkProcessing()
    {
        if (Status is TniReportGenerationStatus.Processing or TniReportGenerationStatus.Completed) throw new InvalidOperationException("Generation is already processing or completed.");
        Status = TniReportGenerationStatus.Processing; AttemptCount++; LastErrorCode = null; UpdatedAtUtc = DateTime.UtcNow;
    }
    public void MarkCompleted()
    {
        if (Status != TniReportGenerationStatus.Processing) throw new InvalidOperationException("Only Processing generation can complete.");
        Status = TniReportGenerationStatus.Completed; CompletedAtUtc = DateTime.UtcNow; UpdatedAtUtc = CompletedAtUtc.Value; LastErrorCode = null;
    }
    public void MarkFailed(string errorCode)
    {
        if (Status != TniReportGenerationStatus.Processing) throw new InvalidOperationException("Only Processing generation can fail.");
        if (string.IsNullOrWhiteSpace(errorCode)) throw new ArgumentException("Error code is required.", nameof(errorCode));
        Status = TniReportGenerationStatus.Failed; LastErrorCode = errorCode[..Math.Min(errorCode.Length, 80)]; UpdatedAtUtc = DateTime.UtcNow;
    }
}
