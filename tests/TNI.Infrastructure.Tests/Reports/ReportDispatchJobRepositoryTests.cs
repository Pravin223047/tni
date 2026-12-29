using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using TNI.Application.Abstractions.Persistence;
using TNI.Domain.Enums;
using TNI.Infrastructure.Persistence.Context;
using TNI.Infrastructure.Persistence.Repositories;

namespace TNI.Infrastructure.Tests.Reports;

public sealed class ReportDispatchJobRepositoryTests
{
    private static async Task<(SqliteConnection Connection, TNIIntelligenceDbContext Db, TniReportDispatchJobRepository Repo)> CreateAsync()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<TNIIntelligenceDbContext>().UseSqlite(connection).Options;
        var db = new TNIIntelligenceDbContext(options);
        await db.Database.EnsureCreatedAsync();
        await db.Database.ExecuteSqlRawAsync("PRAGMA foreign_keys = OFF;");
        return (connection, db, new TniReportDispatchJobRepository(db));
    }

    [Fact]
    public async Task Enqueue_IsIdempotentForAssessment()
    {
        var (connection, db, repo) = await CreateAsync();
        await using (connection)
        await using (db)
        {
            var assessmentId = Guid.NewGuid();
            var appId = Guid.NewGuid();
            var first = await repo.EnqueueAsync(assessmentId, appId);
            var second = await repo.EnqueueAsync(assessmentId, appId);
            Assert.Equal(first.Id, second.Id);
            Assert.Single(await db.TniReportDispatchJobs.ToListAsync());
        }
    }

    [Fact]
    public async Task Claim_ClaimsPendingJobOnlyOnceAndIncrementsAttempt()
    {
        var (connection, db, repo) = await CreateAsync();
        await using (connection)
        await using (db)
        {
            await repo.EnqueueAsync(Guid.NewGuid(), Guid.NewGuid());
            var first = await repo.TryClaimNextAsync(5, TimeSpan.FromMinutes(10));
            var second = await repo.TryClaimNextAsync(5, TimeSpan.FromMinutes(10));
            Assert.NotNull(first);
            Assert.Equal(1, first!.AttemptCount);
            Assert.Null(second);
        }
    }

    [Fact]
    public async Task Claim_ReclaimsStaleProcessingJobAfterWorkerRestart()
    {
        var (connection, db, repo) = await CreateAsync();
        await using (connection)
        await using (db)
        {
            var job = await repo.EnqueueAsync(Guid.NewGuid(), Guid.NewGuid());
            Assert.NotNull(await repo.TryClaimNextAsync(5, TimeSpan.FromMinutes(1)));
            await db.TniReportDispatchJobs.Where(x => x.Id == job.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.UpdatedAtUtc, DateTime.UtcNow.AddMinutes(-20)));
            var reclaimed = await repo.TryClaimNextAsync(5, TimeSpan.FromMinutes(10));
            Assert.NotNull(reclaimed);
            Assert.Equal(2, reclaimed!.AttemptCount);
        }
    }

    [Fact]
    public async Task FailedJob_RespectsRetryBackoff()
    {
        var (connection, db, repo) = await CreateAsync();
        await using (connection)
        await using (db)
        {
            var job = await repo.EnqueueAsync(Guid.NewGuid(), Guid.NewGuid());
            await repo.TryClaimNextAsync(5, TimeSpan.FromMinutes(10));
            await repo.MarkFailedAsync(job.Id, "SyntheticSmtpFailure", TimeSpan.FromHours(1), 5);
            Assert.Null(await repo.TryClaimNextAsync(5, TimeSpan.FromMinutes(10)));
            var row = await db.TniReportDispatchJobs.AsNoTracking().SingleAsync(x => x.Id == job.Id);
            Assert.Equal(TniReportDispatchStatus.Failed, row.Status);
            Assert.Equal("SyntheticSmtpFailure", row.LastErrorCode);
        }
    }

    [Fact]
    public async Task FailedJob_IsNotClaimedAfterMaxAttempts()
    {
        var (connection, db, repo) = await CreateAsync();
        await using (connection)
        await using (db)
        {
            var job = await repo.EnqueueAsync(Guid.NewGuid(), Guid.NewGuid());
            await repo.TryClaimNextAsync(1, TimeSpan.FromMinutes(10));
            await repo.MarkFailedAsync(job.Id, "SyntheticFailure", TimeSpan.Zero, 1);
            Assert.Null(await repo.TryClaimNextAsync(1, TimeSpan.FromMinutes(10)));
        }
    }

    [Fact]
    public async Task Claim_ReclaimsStaleProcessingJobEvenAtMaxAttempts()
    {
        var (connection, db, repo) = await CreateAsync();
        await using (connection)
        await using (db)
        {
            var job = await repo.EnqueueAsync(Guid.NewGuid(), Guid.NewGuid());
            Assert.NotNull(await repo.TryClaimNextAsync(1, TimeSpan.FromMinutes(1)));
            await db.TniReportDispatchJobs.Where(x => x.Id == job.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.UpdatedAtUtc, DateTime.UtcNow.AddMinutes(-20)));
            var reclaimed = await repo.TryClaimNextAsync(1, TimeSpan.FromMinutes(10));
            Assert.NotNull(reclaimed);
            Assert.Equal(TniReportDispatchStatus.Processing, reclaimed!.Status);
            Assert.Equal(1, reclaimed.AttemptCount);
        }
    }

    [Fact]
    public async Task Requeue_RecoversStaleProcessingButLeavesFreshLeaseAlone()
    {
        var (connection, db, repo) = await CreateAsync();
        await using (connection)
        await using (db)
        {
            var assessmentId = Guid.NewGuid();
            var appId = Guid.NewGuid();
            var job = await repo.EnqueueAsync(assessmentId, appId);
            Assert.NotNull(await repo.TryClaimNextAsync(5, TimeSpan.FromMinutes(10)));

            var fresh = await repo.RequeueAsync(assessmentId, appId);
            Assert.Equal(TniReportDispatchStatus.Processing, fresh.Status);
            Assert.Equal(1, fresh.AttemptCount);

            await db.TniReportDispatchJobs.Where(x => x.Id == job.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.UpdatedAtUtc, DateTime.UtcNow.AddMinutes(-20)));
            var recovered = await repo.RequeueAsync(assessmentId, appId);
            Assert.Equal(TniReportDispatchStatus.Pending, recovered.Status);
            Assert.Equal(0, recovered.AttemptCount);
            Assert.True(recovered.NextAttemptAtUtc <= DateTime.UtcNow.AddSeconds(5));
        }
    }

    [Fact]
    public async Task Enqueue_ClearsCompletedAndErrorStateWhenRequeueing()
    {
        var (connection, db, repo) = await CreateAsync();
        await using (connection)
        await using (db)
        {
            var assessmentId = Guid.NewGuid();
            var appId = Guid.NewGuid();
            var job = await repo.EnqueueAsync(assessmentId, appId);
            await db.TniReportDispatchJobs.Where(x => x.Id == job.Id)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(x => x.Status, TniReportDispatchStatus.Completed)
                    .SetProperty(x => x.CompletedAtUtc, DateTime.UtcNow)
                    .SetProperty(x => x.LastErrorCode, "SyntheticFailure"));
            await repo.EnqueueAsync(assessmentId, appId);
            var row = await db.TniReportDispatchJobs.AsNoTracking().SingleAsync(x => x.Id == job.Id);
            Assert.Equal(TniReportDispatchStatus.Pending, row.Status);
            Assert.Null(row.CompletedAtUtc);
            Assert.Null(row.LastErrorCode);
        }
    }
}
