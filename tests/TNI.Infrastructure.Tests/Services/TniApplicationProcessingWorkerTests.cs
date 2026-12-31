using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using TNI.Application.Abstractions.Persistence;
using TNI.Application.Abstractions.Processing;
using TNI.Domain.Entities;
using TNI.Infrastructure.Services.Processing;

namespace TNI.Infrastructure.Tests.Services;

public sealed class TniApplicationProcessingWorkerTests
{
    [Fact]
    public async Task ProcessNextJobOnceAsync_ClaimsAndCompletesHandledJob()
    {
        var repo = new FakeJobs(); var events = new FakeEvents();
        var worker = CreateWorker(repo, events, new FixedProcessor(ProcessingJobOutcome.Handled));
        Assert.True(await worker.ProcessNextJobOnceAsync());
        Assert.Equal(1, repo.ClaimCount); Assert.Equal(1, repo.CompleteCount);
        Assert.Contains(events.Items, x => x.EventType == "ProcessingStarted" && x.ActorRole == "System");
    }

    [Fact]
    public async Task ProcessNextJobOnceAsync_RenewsLeaseUsingHeartbeat()
    {
        // Deterministic: the processor finishes only after a heartbeat
        // renewal has actually happened. A fixed processor delay raced
        // thread-pool scheduling on loaded machines: the delay could
        // elapse and cancel the heartbeat loop before its first
        // renewal ran, failing RenewCount > 0 spuriously.
        var repo = new FakeJobs(); var processor = new RenewalWaitingProcessor(repo);
        var worker = CreateWorker(repo, new FakeEvents(), processor, TimeSpan.FromMilliseconds(200), TimeSpan.FromMilliseconds(5));
        await worker.ProcessNextJobOnceAsync();
        Assert.True(repo.RenewCount > 0);
        Assert.Equal(1, repo.CompleteCount);
    }

    [Fact]
    public async Task ProcessNextJobOnceAsync_LeaseLossPreventsCompletion()
    {
        var repo = new FakeJobs { RenewResult = false };
        var processor = new RenewalWaitingProcessor(repo);
        var worker = CreateWorker(repo, new FakeEvents(), processor, TimeSpan.FromMilliseconds(200), TimeSpan.FromMilliseconds(5));
        await worker.ProcessNextJobOnceAsync();
        Assert.True(repo.RenewCount > 0);
        Assert.Equal(0, repo.CompleteCount);
        Assert.Equal(0, repo.FailCount);
    }

    [Fact]
    public async Task ProcessNextJobOnceAsync_ProcessorFailureSchedulesRetry()
    {
        var repo = new FakeJobs(); var events = new FakeEvents();
        var worker = CreateWorker(repo, events, new ThrowingProcessor());
        Assert.True(await worker.ProcessNextJobOnceAsync());
        Assert.Equal(1, repo.FailCount);
        Assert.Contains(events.Items, x => x.EventType == "ProcessingFailed" && x.ActorRole == "System");
    }

    private static TniApplicationProcessingWorker CreateWorker(FakeJobs jobs, FakeEvents events, IApplicationProcessingJobProcessor processor,
        TimeSpan? lease = null, TimeSpan? heartbeat = null)
    {
        var services = new ServiceCollection();
        services.AddSingleton<ITniApplicationProcessingJobRepository>(jobs);
        services.AddSingleton<ITniApplicationWorkflowEventWriter>(events);
        services.AddSingleton(processor);
        var provider = services.BuildServiceProvider();
        return new TniApplicationProcessingWorker(provider.GetRequiredService<IServiceScopeFactory>(), NullLogger<TniApplicationProcessingWorker>.Instance,
            lease ?? TimeSpan.FromSeconds(2), heartbeat ?? TimeSpan.FromMilliseconds(200), TimeSpan.Zero, TimeSpan.FromMilliseconds(10));
    }

    private sealed class FakeJobs : ITniApplicationProcessingJobRepository
    {
        private readonly TniApplicationProcessingJob _job = TniApplicationProcessingJob.Create(Guid.NewGuid(), "worker-test");
        public int ClaimCount, CompleteCount, FailCount, RenewCount; public bool RenewResult = true;
        public TaskCompletionSource Renewed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<TniApplicationProcessingJob> EnqueueAsync(Guid applicationId, string idempotencyKey, int maxAttempts = 5, CancellationToken ct = default) => Task.FromResult(_job);
        public Task<TniApplicationProcessingJob?> TryClaimNextAsync(TimeSpan leaseDuration, CancellationToken ct = default)
        { ClaimCount++; typeof(TniApplicationProcessingJob).GetProperty(nameof(TniApplicationProcessingJob.LeaseToken))!.SetValue(_job, Guid.NewGuid()); return Task.FromResult<TniApplicationProcessingJob?>(_job); }
        public Task<bool> RenewLeaseAsync(Guid jobId, Guid leaseToken, TimeSpan leaseDuration, CancellationToken ct = default)
        { RenewCount++; Renewed.TrySetResult(); return Task.FromResult(RenewResult); }
        public Task<bool> MarkCompletedAsync(Guid jobId, Guid leaseToken, CancellationToken ct = default)
        { CompleteCount++; return Task.FromResult(true); }
        public Task<bool> MarkFailedAsync(Guid jobId, Guid leaseToken, string errorCode, TimeSpan retryDelay, CancellationToken ct = default)
        { FailCount++; return Task.FromResult(true); }
        public Task<bool> UpdateProgressAsync(Guid jobId, Guid leaseToken, int percent, string stage, string? message, CancellationToken ct = default) => Task.FromResult(true);
        public Task<bool> UpdateProgressByApplicationAsync(Guid applicationId, int percent, string stage, string? message, CancellationToken ct = default) => Task.FromResult(true);
        public Task<TniApplicationProcessingJob?> GetLatestByApplicationIdAsync(Guid applicationId, CancellationToken ct = default) => Task.FromResult<TniApplicationProcessingJob?>(_job);
    }

    private sealed class FakeEvents : ITniApplicationWorkflowEventWriter
    {
        public List<TniApplicationWorkflowEvent> Items { get; } = [];
        public Task AddAsync(TniApplicationWorkflowEvent workflowEvent, CancellationToken cancellationToken = default)
        { Items.Add(workflowEvent); return Task.CompletedTask; }
    }
    private sealed class FixedProcessor(ProcessingJobOutcome outcome) : IApplicationProcessingJobProcessor
    { public Task<ProcessingJobOutcome> ProcessAsync(Guid applicationId, Guid jobId, Guid leaseToken, string correlationId, CancellationToken cancellationToken) => Task.FromResult(outcome); }
    private sealed class RenewalWaitingProcessor(FakeJobs jobs) : IApplicationProcessingJobProcessor
    { public async Task<ProcessingJobOutcome> ProcessAsync(Guid applicationId, Guid jobId, Guid leaseToken, string correlationId, CancellationToken cancellationToken) { await jobs.Renewed.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken); if (!jobs.RenewResult) await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken); return ProcessingJobOutcome.Handled; } }
    private sealed class ThrowingProcessor : IApplicationProcessingJobProcessor
    { public Task<ProcessingJobOutcome> ProcessAsync(Guid applicationId, Guid jobId, Guid leaseToken, string correlationId, CancellationToken cancellationToken) => throw new InvalidOperationException("transient"); }
}
