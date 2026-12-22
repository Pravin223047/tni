using Microsoft.EntityFrameworkCore;
using Microsoft.Data.Sqlite;
using TNI.Infrastructure.Persistence.Context;
using TNI.Domain.Entities;
using TNI.Infrastructure.Identity;
using TNI.Infrastructure.Persistence.Repositories;

namespace TNI.Infrastructure.Tests.Persistence;

public sealed class TniApplicationProcessingJobRepositoryTests
{
    [Fact]
    public async Task EnqueueAsync_IsIdempotentForSameKey()
    {
        await using var fixture = new TestDatabaseFixture();
        var app = await AddApplicationAsync(fixture.Context);
        var repo = new TniApplicationProcessingJobRepository(fixture.Context);
        var first = await repo.EnqueueAsync(app.Id, "submission-1");
        var second = await repo.EnqueueAsync(app.Id, "submission-1");
        Assert.Equal(first.Id, second.Id);
        Assert.Equal(1, await fixture.Context.TniApplicationProcessingJobs.CountAsync());
    }

    [Fact]
    public async Task TryClaimNextAsync_HasSingleWinnerUnderConcurrentContention()
    {
        var connectionString = $"Data Source=processing-{Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var keeper = new SqliteConnection(connectionString);
        await keeper.OpenAsync();
        var options = new DbContextOptionsBuilder<TNIIntelligenceDbContext>().UseSqlite(connectionString).Options;
        Guid jobId;
        await using (var setup = new TNIIntelligenceDbContext(options))
        {
            await setup.Database.EnsureCreatedAsync();
            var app = await AddApplicationAsync(setup);
            var queued = await new TniApplicationProcessingJobRepository(setup).EnqueueAsync(app.Id, "claim-contention");
            jobId = queued.Id;
        }
        await using var contextA = new TNIIntelligenceDbContext(options);
        await using var contextB = new TNIIntelligenceDbContext(options);
        var repoA = new TniApplicationProcessingJobRepository(contextA);
        var repoB = new TniApplicationProcessingJobRepository(contextB);
        var results = await Task.WhenAll(repoA.TryClaimNextAsync(TimeSpan.FromMinutes(2)), repoB.TryClaimNextAsync(TimeSpan.FromMinutes(2)));
        Assert.Single(results, x => x is not null);
        var winner = results.Single(x => x is not null)!;
        Assert.Equal(jobId, winner.Id);
        Assert.False(await repoA.MarkCompletedAsync(winner.Id, Guid.NewGuid()));
        Assert.True(await repoA.MarkCompletedAsync(winner.Id, winner.LeaseToken!.Value));
    }

    [Fact]
    public async Task TryClaimNextAsync_ReclaimsExpiredLease()
    {
        await using var fixture = new TestDatabaseFixture();
        var app = await AddApplicationAsync(fixture.Context);
        var repo = new TniApplicationProcessingJobRepository(fixture.Context);
        await repo.EnqueueAsync(app.Id, "lease-1");
        var first = await repo.TryClaimNextAsync(TimeSpan.FromMinutes(1)); Assert.NotNull(first);
        await fixture.Context.TniApplicationProcessingJobs.Where(x => x.Id == first!.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.LeaseExpiresAtUtc, DateTime.UtcNow.AddSeconds(-1)));
        var recovered = await repo.TryClaimNextAsync(TimeSpan.FromMinutes(1));
        Assert.NotNull(recovered); Assert.NotEqual(first.LeaseToken, recovered!.LeaseToken);
        Assert.False(await repo.RenewLeaseAsync(first.Id, first.LeaseToken!.Value, TimeSpan.FromMinutes(1)));
    }

    [Fact]
    public async Task MarkFailedAsync_RetriesThenPersistsTerminalFailure()
    {
        await using var fixture = new TestDatabaseFixture();
        var app = await AddApplicationAsync(fixture.Context);
        var repo = new TniApplicationProcessingJobRepository(fixture.Context);
        var job = await repo.EnqueueAsync(app.Id, "retry-1", maxAttempts: 2);
        var first = await repo.TryClaimNextAsync(TimeSpan.FromMinutes(1)); Assert.NotNull(first);
        Assert.True(await repo.MarkFailedAsync(job.Id, first!.LeaseToken!.Value, "Transient", TimeSpan.Zero));
        var second = await repo.TryClaimNextAsync(TimeSpan.FromMinutes(1)); Assert.NotNull(second);
        Assert.True(await repo.MarkFailedAsync(job.Id, second!.LeaseToken!.Value, "Permanent", TimeSpan.Zero));
        var stored = await fixture.Context.TniApplicationProcessingJobs.AsNoTracking().SingleAsync(x => x.Id == job.Id);
        Assert.Equal(TniProcessingJobStatus.Failed, stored.Status);
        Assert.Equal(2, stored.AttemptCount);
        Assert.Equal("Permanent", stored.LastErrorCode);
        Assert.Null(await repo.TryClaimNextAsync(TimeSpan.FromMinutes(1)));
    }

    private static async Task<TniApplication> AddApplicationAsync(TNIIntelligenceDbContext context)
    {
        var application = TniApplication.Create(
            Guid.NewGuid(), "YASH-EMP-001", $"TNI-{Guid.NewGuid():N}", "Azure Developer Associate", "Microsoft", "AZ-204", "Cloud",
            new DateTime(2026, 12, 1), "Passed", 5000m, "SCH-2026-001", new DateTime(2026, 11, 1), null,
            5000m, 0m, 0m, 5000m, null);
        var email = $"{application.EmployeeUserId:N}@example.com";
        context.Users.Add(new ApplicationUser
        {
            Id = application.EmployeeUserId,
            EmployeeId = $"TEST-{application.EmployeeUserId:N}",
            FullName = "Test Employee",
            Email = email,
            NormalizedEmail = email.ToUpperInvariant(),
            UserName = email,
            NormalizedUserName = email.ToUpperInvariant(),
            EmailConfirmed = true,
            IsCompanyEmailVerified = true
        });
        context.TniApplications.Add(application);
        await context.SaveChangesAsync();
        return application;
    }
}
