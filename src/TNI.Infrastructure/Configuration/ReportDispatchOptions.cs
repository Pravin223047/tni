namespace TNI.Infrastructure.Configuration;

public sealed class ReportDispatchOptions
{
    public const string SectionName = "ReportDispatch";
    public bool Enabled { get; set; } = true;
    public int PollIntervalSeconds { get; set; } = 5;
    public int MaxAttempts { get; set; } = 5;
    public int InitialRetryDelaySeconds { get; set; } = 30;
    public int MaxRetryDelaySeconds { get; set; } = 1800;
    public int ProcessingLeaseMinutes { get; set; } = 15;
}
