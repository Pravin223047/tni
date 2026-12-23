using TNI.Domain.Entities;
using Xunit;

namespace TNI.Domain.Tests.Entities;

public sealed class TniFinalDecisionJobTests
{
    [Fact]
    public void Create_ProducesPendingJobWithStableMessageId()
    {
        var job = TniFinalDecisionJob.Create(Guid.NewGuid(), "Approve");

        Assert.Equal("Pending", job.Status);
        Assert.Equal(0, job.AttemptCount);
        Assert.Contains(job.Id.ToString("N"), job.MessageId);
        Assert.Null(job.NextAttemptAtUtc);
        Assert.Null(job.CompletedAtUtc);
    }

    [Fact]
    public void ProcessingAndSent_CompleteTheJob()
    {
        var job = TniFinalDecisionJob.Create(Guid.NewGuid(), "Approve");
        var now = DateTime.UtcNow;

        job.MarkProcessing(now);
        job.MarkSent(now.AddSeconds(1));

        Assert.Equal("Sent", job.Status);
        Assert.Equal(1, job.AttemptCount);
        Assert.Equal(now.AddSeconds(1), job.CompletedAtUtc);
        Assert.Null(job.NextAttemptAtUtc);
    }

    [Fact]
    public void FailedAttempt_SchedulesRetry_AndExhaustionIsTerminal()
    {
        var job = TniFinalDecisionJob.Create(Guid.NewGuid(), "Reject");
        var now = DateTime.UtcNow;

        job.MarkProcessing(now);
        job.MarkFailed("smtp-failure", now, maxAttempts: 2, TimeSpan.FromSeconds(30));

        Assert.Equal("Pending", job.Status);
        Assert.Equal(now.AddSeconds(30), job.NextAttemptAtUtc);
        Assert.Equal("smtp-failure", job.LastErrorCode);

        job.MarkProcessing(now.AddMinutes(1));
        job.MarkFailed("smtp-failure", now.AddMinutes(1), maxAttempts: 2, TimeSpan.FromSeconds(30));

        Assert.Equal("Failed", job.Status);
        Assert.Null(job.NextAttemptAtUtc);
    }
}
