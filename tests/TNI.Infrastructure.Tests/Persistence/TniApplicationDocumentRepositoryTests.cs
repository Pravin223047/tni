using Microsoft.EntityFrameworkCore;

using TNI.Domain.Entities;

using TNI.Domain.Enums;

using TNI.Infrastructure.Identity;

using TNI.Infrastructure.Persistence.Context;

using TNI.Infrastructure.Persistence.Repositories;

namespace TNI.Infrastructure.Tests.Persistence;

public sealed class TniApplicationDocumentRepositoryTests

{

    [Fact]

    public async Task TryClaimDocumentForRetryAsync_EligibleDocument_ShouldSucceed()

    {

        await using var fixture = new TestDatabaseFixture();

        var document = await CreateFailedDocumentAsync(

            fixture.Context,

            DateTime.UtcNow.AddMinutes(-1));

        var repository = new TniApplicationDocumentRepository(

            fixture.Context);

        var result = await repository.TryClaimDocumentForRetryAsync(

            document.Id,

            DateTime.UtcNow,

            3);

        Assert.True(result);

        var updatedDocument = await fixture.Context.TniApplicationDocuments

            .AsNoTracking()

            .FirstAsync(x => x.Id == document.Id);

        Assert.Equal(

            DocumentVerificationStatus.Processing,

            updatedDocument.VerificationStatus);

        Assert.Equal(2, updatedDocument.ProcessingAttemptCount);

    }

    [Fact]

    public async Task TryClaimDocumentForRetryAsync_SameDocumentTwice_ShouldOnlyClaimOnce()

    {

        await using var fixture = new TestDatabaseFixture();

        var document = await CreateFailedDocumentAsync(

            fixture.Context,

            DateTime.UtcNow.AddMinutes(-1));

        var repository = new TniApplicationDocumentRepository(

            fixture.Context);

        var firstClaim = await repository.TryClaimDocumentForRetryAsync(

            document.Id,

            DateTime.UtcNow,

            3);

        var secondClaim = await repository.TryClaimDocumentForRetryAsync(

            document.Id,

            DateTime.UtcNow,

            3);

        Assert.True(firstClaim);

        Assert.False(secondClaim);

        var updatedDocument = await fixture.Context.TniApplicationDocuments

            .AsNoTracking()

            .FirstAsync(x => x.Id == document.Id);

        Assert.Equal(2, updatedDocument.ProcessingAttemptCount);

    }

    [Fact]

    public async Task TryRefreshProcessingHeartbeatAsync_ProcessingDocument_ShouldSucceed()

    {

        await using var fixture = new TestDatabaseFixture();

        var document = await CreateProcessingDocumentAsync(

            fixture.Context);

        var repository = new TniApplicationDocumentRepository(

            fixture.Context);

        var heartbeatTime = DateTime.UtcNow;

        var result = await repository.TryRefreshProcessingHeartbeatAsync(

            document.Id,

            heartbeatTime);

        Assert.True(result);

        var updatedDocument = await fixture.Context.TniApplicationDocuments

            .AsNoTracking()

            .FirstAsync(x => x.Id == document.Id);

        Assert.NotNull(updatedDocument.ProcessingHeartbeatAt);

        Assert.Equal(

            heartbeatTime,

            updatedDocument.ProcessingHeartbeatAt);

    }

    [Fact]

    public async Task TryRecoverStaleProcessingDocumentAsync_ExpiredHeartbeat_ShouldRecoverDocument()

    {

        await using var fixture = new TestDatabaseFixture();

        var document = await CreateProcessingDocumentAsync(

            fixture.Context);

        var now = DateTime.UtcNow;

        var cutoffTime = now.AddMinutes(-15);

        var expiredHeartbeat = now.AddMinutes(-20);

        await fixture.Context.TniApplicationDocuments

            .Where(x => x.Id == document.Id)

            .ExecuteUpdateAsync(setters => setters

                .SetProperty(

                    x => x.ProcessingHeartbeatAt,

                    (DateTime?)expiredHeartbeat));

        var repository = new TniApplicationDocumentRepository(

            fixture.Context);

        var result =

            await repository.TryRecoverStaleProcessingDocumentAsync(

                document.Id,

                cutoffTime,

                now,

                now.AddMinutes(5),

                3);

        Assert.True(result);

        var updatedDocument = await fixture.Context.TniApplicationDocuments

            .AsNoTracking()

            .FirstAsync(x => x.Id == document.Id);

        Assert.Equal(

            DocumentVerificationStatus.Failed,

            updatedDocument.VerificationStatus);

        Assert.Null(updatedDocument.ProcessingHeartbeatAt);

        Assert.Null(updatedDocument.ProcessingStartedAt);

        Assert.NotNull(updatedDocument.NextRetryAt);

    }

    [Fact]

    public async Task TryRecoverStaleProcessingDocumentAsync_RenewedHeartbeat_ShouldNotRecoverDocument()

    {

        await using var fixture = new TestDatabaseFixture();

        var document = await CreateProcessingDocumentAsync(

            fixture.Context);

        var now = DateTime.UtcNow;

        var cutoffTime = now.AddMinutes(-15);

        await fixture.Context.TniApplicationDocuments

            .Where(x => x.Id == document.Id)

            .ExecuteUpdateAsync(setters => setters

                .SetProperty(

                    x => x.ProcessingHeartbeatAt,

                    (DateTime?)now));

        var repository = new TniApplicationDocumentRepository(

            fixture.Context);

        var result =

            await repository.TryRecoverStaleProcessingDocumentAsync(

                document.Id,

                cutoffTime,

                now,

                now.AddMinutes(5),

                3);

        Assert.False(result);

        var updatedDocument = await fixture.Context.TniApplicationDocuments

            .AsNoTracking()

            .FirstAsync(x => x.Id == document.Id);

        Assert.Equal(

            DocumentVerificationStatus.Processing,

            updatedDocument.VerificationStatus);

    }

    [Fact]

    public async Task TryClaimDocumentForRetryAsync_ExhaustedAttempts_ShouldNotClaim()

    {

        await using var fixture = new TestDatabaseFixture();

        var document = await CreateDocumentAsync(fixture.Context);

        for (var attempt = 0; attempt < 3; attempt++)

        {

            document.StartProcessing();

            document.MarkProcessingFailed(

                "Simulated technical failure.",

                DateTime.UtcNow.AddMinutes(-1),

                3);

        }

        await fixture.Context.SaveChangesAsync();

        var repository = new TniApplicationDocumentRepository(

            fixture.Context);

        var result = await repository.TryClaimDocumentForRetryAsync(

            document.Id,

            DateTime.UtcNow,

            3);

        Assert.False(result);

        var updatedDocument = await fixture.Context.TniApplicationDocuments

            .AsNoTracking()

            .FirstAsync(x => x.Id == document.Id);

        Assert.Equal(3, updatedDocument.ProcessingAttemptCount);

        Assert.Null(updatedDocument.NextRetryAt);

        Assert.Equal(

            DocumentVerificationStatus.Failed,

            updatedDocument.VerificationStatus);

    }

    [Fact]
    public async Task TryAcquireAnalysisLeaseAsync_ConcurrentClaim_ShouldOnlyAcquireOnce()
    {
        await using var fixture = new TestDatabaseFixture();
        var document = await CreateDocumentAsync(fixture.Context);
        var repository = new TniApplicationDocumentRepository(fixture.Context);
        var now = DateTime.UtcNow;

        var first = await repository.TryAcquireAnalysisLeaseAsync(document.Id, Guid.NewGuid(), now, now.AddMinutes(5));
        var second = await repository.TryAcquireAnalysisLeaseAsync(document.Id, Guid.NewGuid(), now, now.AddMinutes(5));

        Assert.True(first);
        Assert.False(second);
    }

    [Fact]
    public async Task TryAcquireAnalysisLeaseAsync_ExpiredLease_CanBeRecovered()
    {
        await using var fixture = new TestDatabaseFixture();
        var document = await CreateDocumentAsync(fixture.Context);
        var repository = new TniApplicationDocumentRepository(fixture.Context);
        var now = DateTime.UtcNow;

        Assert.True(await repository.TryAcquireAnalysisLeaseAsync(document.Id, Guid.NewGuid(), now.AddHours(-3), now.AddHours(-2)));
        Assert.True(await repository.TryAcquireAnalysisLeaseAsync(document.Id, Guid.NewGuid(), now, now.AddHours(2)));
    }

    private static async Task<TniApplicationDocument> CreateFailedDocumentAsync(

        TNIIntelligenceDbContext context,

        DateTime retryAt)

    {

        var document = await CreateDocumentAsync(context);

        document.StartProcessing();

        document.MarkProcessingFailed(

            "Simulated technical failure.",

            retryAt,

            3);

        await context.SaveChangesAsync();

        return document;

    }

    private static async Task<TniApplicationDocument> CreateProcessingDocumentAsync(

        TNIIntelligenceDbContext context)

    {

        var document = await CreateDocumentAsync(context);

        document.StartProcessing();

        await context.SaveChangesAsync();

        return document;

    }

    private static async Task<TniApplicationDocument> CreateDocumentAsync(

        TNIIntelligenceDbContext context)

    {

        var employeeId = Guid.NewGuid();

        var email = $"{employeeId:N}@example.com";

        context.Users.Add(new ApplicationUser

        {

            Id = employeeId,

            EmployeeId = $"EMP-{employeeId:N}"[..12],

            FullName = "Test Employee",

            Email = email,

            NormalizedEmail = email.ToUpperInvariant(),

            UserName = email,

            NormalizedUserName = email.ToUpperInvariant(),

            EmailConfirmed = true,

            IsCompanyEmailVerified = true

        });

        var application = TniApplication.Create(

            employeeId,

            "YASH-EMP-001",

            $"TNI-TEST-{Guid.NewGuid():N}",

            "Microsoft Azure Developer Associate",

            "Microsoft",

            "AZ-204",

            "Cloud Computing",

            new DateTime(2026, 12, 1),

            "Passed",

            5000m,

            "SCH-2026-001",

            new DateTime(2026, 11, 1),

            "Approved certification scholarship",

            5000m,

            500m,

            0m,

            4500m,

            "Partner discount applied");

        context.TniApplications.Add(application);

        var document = TniApplicationDocument.Create(

            application.Id,

            employeeId,

            TniDocumentType.BankStatement,

            "bank-statement.pdf",

            $"applications/{application.Id}/bank-statement.pdf",

            new string('A', 64),

            "application/pdf",

            1024);

        context.TniApplicationDocuments.Add(document);

        await context.SaveChangesAsync();

        return document;

    }

}
