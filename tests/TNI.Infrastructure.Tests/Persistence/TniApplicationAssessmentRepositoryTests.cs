using Microsoft.EntityFrameworkCore;
using TNI.Domain.Entities;
using TNI.Infrastructure.Identity;
using TNI.Infrastructure.Persistence.Repositories;

namespace TNI.Infrastructure.Tests.Persistence;

public sealed class TniApplicationAssessmentRepositoryTests
{
    [Fact]
    public async Task AddOrGetExistingAsync_ShouldPersistAssessmentSnapshot()
    {
        await using var fixture = new TestDatabaseFixture();
        var application = await CreateApplicationAsync(fixture.Context);
        var repository = new TniApplicationAssessmentRepository(
            fixture.Context);

        var snapshot = CreateSnapshot(

            application.Id,

            "FINGERPRINT-001");

        var result = await repository.AddOrGetExistingAsync(snapshot);

        Assert.NotNull(result);

        Assert.Equal(snapshot.Id, result.Id);

        Assert.Equal(application.Id, result.ApplicationId);

        Assert.Equal("FINGERPRINT-001", result.EvidenceFingerprint);

        var saved = await fixture.Context.TniApplicationAssessments

            .AsNoTracking()

            .SingleAsync(x => x.Id == snapshot.Id);

        Assert.Equal(snapshot.AssessmentJson, saved.AssessmentJson);

        Assert.Equal(snapshot.PolicyVersion, saved.PolicyVersion);

    }

    [Fact]

    public async Task GetByFingerprintAsync_ShouldReturnMatchingSnapshot()

    {

        await using var fixture = new TestDatabaseFixture();

        var application = await CreateApplicationAsync(fixture.Context);

        var repository = new TniApplicationAssessmentRepository(

            fixture.Context);

        var snapshot = CreateSnapshot(

            application.Id,

            "FINGERPRINT-002");

        await repository.AddOrGetExistingAsync(snapshot);

        var result = await repository.GetByFingerprintAsync(

            application.Id,

            "FINGERPRINT-002",

            "YASH-INDIA-2025-REV2.1-POC-2");

        Assert.NotNull(result);

        Assert.Equal(snapshot.Id, result.Id);

        Assert.Equal(snapshot.ApplicationId, result.ApplicationId);

    }

    [Fact]

    public async Task GetByFingerprintAsync_WhenFingerprintDoesNotMatch_ShouldReturnNull()

    {

        await using var fixture = new TestDatabaseFixture();

        var application = await CreateApplicationAsync(fixture.Context);

        var repository = new TniApplicationAssessmentRepository(

            fixture.Context);

        var snapshot = CreateSnapshot(

            application.Id,

            "FINGERPRINT-003");

        await repository.AddOrGetExistingAsync(snapshot);

        var result = await repository.GetByFingerprintAsync(

            application.Id,

            "DIFFERENT-FINGERPRINT",

            "YASH-INDIA-2025-REV2.1-POC-2");

        Assert.Null(result);

    }

    [Fact]

    public async Task GetHistoryAsync_ShouldReturnAssessmentsNewestFirst()

    {

        await using var fixture = new TestDatabaseFixture();

        var application = await CreateApplicationAsync(fixture.Context);

        var repository = new TniApplicationAssessmentRepository(

            fixture.Context);

        var olderSnapshot = CreateSnapshot(

            application.Id,

            "FINGERPRINT-004");

        var newerSnapshot = CreateSnapshot(

            application.Id,

            "FINGERPRINT-005");

        await repository.AddOrGetExistingAsync(olderSnapshot);

        // Ensure distinct assessment timestamps.

        await fixture.Context.TniApplicationAssessments

            .Where(x => x.Id == olderSnapshot.Id)

            .ExecuteUpdateAsync(setters => setters

                .SetProperty(

                    x => x.AssessedAt,

                    DateTime.UtcNow.AddMinutes(-5)));

        await repository.AddOrGetExistingAsync(newerSnapshot);

        var history = await repository.GetHistoryAsync(

            application.Id);

        Assert.Equal(2, history.Count);

        Assert.Equal(

            newerSnapshot.Id,

            history[0].Id);

        Assert.Equal(

            olderSnapshot.Id,

            history[1].Id);

    }

    [Fact]

    public async Task UniqueIndex_ShouldRejectDuplicateFingerprintAndPolicyVersion()

    {

        await using var fixture = new TestDatabaseFixture();

        var application = await CreateApplicationAsync(fixture.Context);

        var firstSnapshot = CreateSnapshot(

            application.Id,

            "FINGERPRINT-006");

        var secondSnapshot = CreateSnapshot(

            application.Id,

            "FINGERPRINT-006");

        fixture.Context.TniApplicationAssessments.Add(firstSnapshot);

        await fixture.Context.SaveChangesAsync();

        fixture.Context.TniApplicationAssessments.Add(secondSnapshot);

        await Assert.ThrowsAsync<DbUpdateException>(

            () => fixture.Context.SaveChangesAsync());

        fixture.Context.Entry(secondSnapshot).State =

            EntityState.Detached;

        var count = await fixture.Context.TniApplicationAssessments

            .CountAsync(x =>

                x.ApplicationId == application.Id &&

                x.EvidenceFingerprint == "FINGERPRINT-006" &&

                x.PolicyVersion == "YASH-INDIA-2025-REV2.1-POC-2");

        Assert.Equal(1, count);

    }

    private static TniApplicationAssessment CreateSnapshot(

        Guid applicationId,

        string fingerprint)

    {

        return TniApplicationAssessment.Create(

            applicationId,

            """{"isWithinPolicy":true,"requiresManualReview":false}""",

            "[]",

            fingerprint,

            "YASH-INDIA-2025-REV2.1-POC-2");

    }

    private static async Task<TniApplication> CreateApplicationAsync(

        TNI.Infrastructure.Persistence.Context.TNIIntelligenceDbContext context)

    {

        var employeeUserId = Guid.NewGuid();

        var email = $"{employeeUserId:N}@example.com";

        context.Users.Add(new ApplicationUser

        {

            Id = employeeUserId,

            EmployeeId = $"EMP-{employeeUserId:N}"[..12],

            FullName = "Assessment Test Employee",

            Email = email,

            NormalizedEmail = email.ToUpperInvariant(),

            UserName = email,

            NormalizedUserName = email.ToUpperInvariant(),

            EmailConfirmed = true,

            IsCompanyEmailVerified = true

        });

        var application = TniApplication.Create(

            employeeUserId,

            "YASH-EMP-001",

            $"TNI-ASSESS-{Guid.NewGuid():N}",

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

        await context.SaveChangesAsync();

        return application;

    }

}
