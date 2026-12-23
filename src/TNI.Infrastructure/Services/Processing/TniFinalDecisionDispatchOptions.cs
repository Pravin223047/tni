namespace TNI.Infrastructure.Services.Processing;

public sealed class TniFinalDecisionDispatchOptions
{
    public const string SectionName = "FinalDecisionDispatch";
    public bool Enabled { get; set; } = true;
    public int PollIntervalSeconds { get; set; } = 15;
    public int MaxAttempts { get; set; } = 5;
    public int InitialRetryDelaySeconds { get; set; } = 60;
    public int MaxRetryDelaySeconds { get; set; } = 3600;
    public int ProcessingLeaseMinutes { get; set; } = 15;
}
