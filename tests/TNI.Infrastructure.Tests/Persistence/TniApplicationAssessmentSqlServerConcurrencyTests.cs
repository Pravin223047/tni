using Microsoft.EntityFrameworkCore;

using TNI.Domain.Entities;

using TNI.Infrastructure.Identity;

using TNI.Infrastructure.Persistence.Context;

using TNI.Infrastructure.Persistence.Repositories;

using Xunit;

namespace TNI.Infrastructure.Tests.Persistence;

public sealed class TniApplicationAssessmentSqlServerConcurrencyTests

{

    [Fact]

    public async Task AddOrGetExistingAsync_ConcurrentRequestsWithSameFingerprint_ReturnSameSnapshot()

    {

        await using var fixture = new SqlServerTestDatabaseFixture();

        await fixture.InitializeAsync();

        var applicationId = Guid.Empty;

        var fingerprint = $"CONCURRENT-{Guid.NewGuid():N}";

        const string policyVersion = "YASH-INDIA-2025-REV2.1-POC-2";

        // Create a unique employee and application for this test.

        await using (var setupContext = fixture.CreateContext())

        {

            var application = await CreateApplicationAsync(setupContext);

            applicationId = application.Id;

        }

        var snapshotA = CreateSnapshot(

            applicationId,

            fingerprint,

            policyVersion);

        var snapshotB = CreateSnapshot(

            applicationId,

            fingerprint,

            policyVersion);

        // Each concurrent operation uses its own DbContext.

        async Task<TniApplicationAssessment?> SaveSnapshotAsync(

            TniApplicationAssessment snapshot)

        {

            await using var context = fixture.CreateContext();

            var repository =

                new TniApplicationAssessmentRepository(context);

            return await repository.AddOrGetExistingAsync(snapshot);

        }

        var results = await Task.WhenAll(

            SaveSnapshotAsync(snapshotA),

            SaveSnapshotAsync(snapshotB));

        Assert.NotNull(results[0]);

        Assert.NotNull(results[1]);

        // Both requests must receive the same persisted snapshot.

        Assert.Equal(results[0]!.Id, results[1]!.Id);

        // Exactly one matching record must exist.

        await using var verificationContext = fixture.CreateContext();

        var savedSnapshots = await verificationContext

            .TniApplicationAssessments

            .AsNoTracking()

            .Where(x =>

                x.ApplicationId == applicationId &&

                x.EvidenceFingerprint == fingerprint &&

                x.PolicyVersion == policyVersion)

            .ToListAsync();

        var savedSnapshot = Assert.Single(savedSnapshots);

        Assert.Equal(results[0]!.Id, savedSnapshot.Id);

    }

    [Fact]

    public async Task AddOrGetExistingAsync_DifferentFingerprint_CreatesSeparateSnapshots()

    {

        await using var fixture = new SqlServerTestDatabaseFixture();

        await fixture.InitializeAsync();

        Guid applicationId;

        await using (var setupContext = fixture.CreateContext())

        {

            var application = await CreateApplicationAsync(setupContext);

            applicationId = application.Id;

        }

        const string policyVersion = "YASH-INDIA-2025-REV2.1-POC-2";

        var firstFingerprint = $"EVIDENCE-A-{Guid.NewGuid():N}";

        var secondFingerprint = $"EVIDENCE-B-{Guid.NewGuid():N}";

        await using (var context = fixture.CreateContext())

        {

            var repository =

                new TniApplicationAssessmentRepository(context);

            await repository.AddOrGetExistingAsync(

                CreateSnapshot(

                    applicationId,

                    firstFingerprint,

                    policyVersion));

        }

        await using (var context = fixture.CreateContext())

        {

            var repository =

                new TniApplicationAssessmentRepository(context);

            await repository.AddOrGetExistingAsync(

                CreateSnapshot(

                    applicationId,

                    secondFingerprint,

                    policyVersion));

        }

        await using var verificationContext = fixture.CreateContext();

        var snapshots = await verificationContext

            .TniApplicationAssessments

            .AsNoTracking()

            .Where(x => x.ApplicationId == applicationId)

            .ToListAsync();

        Assert.Equal(2, snapshots.Count);

        Assert.Contains(

            snapshots,

            x => x.EvidenceFingerprint == firstFingerprint);

        Assert.Contains(

            snapshots,

            x => x.EvidenceFingerprint == secondFingerprint);

    }

    private static TniApplicationAssessment CreateSnapshot(

        Guid applicationId,

        string fingerprint,

        string policyVersion)

    {

        return TniApplicationAssessment.Create(

            applicationId,

            """{"isWithinPolicy":true,"requiresManualReview":false}""",

            "[]",

            fingerprint,

            policyVersion);

    }

    private static async Task<TniApplication> CreateApplicationAsync(

        TNIIntelligenceDbContext context)

    {

        var employeeUserId = Guid.NewGuid();

        var email = $"{employeeUserId:N}@example.com";

        context.Users.Add(new ApplicationUser

        {

            Id = employeeUserId,

            EmployeeId = $"EMP-{employeeUserId:N}"[..12],

            FullName = "SQL Server Concurrency Test Employee",

            Email = email,

            NormalizedEmail = email.ToUpperInvariant(),

            UserName = email,

            NormalizedUserName = email.ToUpperInvariant(),

            EmailConfirmed = true,

            IsCompanyEmailVerified = true

        });

        var application = TniApplication.Create(

            employeeUserId,

            "YASH-TEST-001",

            $"TNI-CONCURRENCY-{Guid.NewGuid():N}",

            "Microsoft Azure Developer Associate",

            "Microsoft",

            "AZ-204",

            "Cloud Computing",

            new DateTime(2026, 12, 1),

            "Passed",

            5000m,

            "SCH-TEST-001",

            new DateTime(2026, 11, 1),

            "SQL Server concurrency integration test",

            5000m,

            500m,

            0m,

            4500m,

            "Test application");

        context.TniApplications.Add(application);

        await context.SaveChangesAsync();

        return application;

    }

    [Fact]

    public async Task AssessmentHistory_WhenNewEvidenceIsAssessed_PreservesOriginalSnapshot()

    {

        await using var fixture = new SqlServerTestDatabaseFixture();

        await fixture.InitializeAsync();

        Guid applicationId;

        await using (var setupContext = fixture.CreateContext())

        {

            var application = await CreateApplicationAsync(setupContext);

            applicationId = application.Id;

        }

        const string policyVersion = "YASH-INDIA-2025-REV2.1-POC-2";

        var originalJson =

            """{"isWithinPolicy":true,"requiresManualReview":false,"individualCost":5000}""";

        var updatedJson =

            """{"isWithinPolicy":false,"requiresManualReview":true,"individualCost":7500}""";

        var originalFingerprint = $"ORIGINAL-{Guid.NewGuid():N}";

        var updatedFingerprint = $"UPDATED-{Guid.NewGuid():N}";

        TniApplicationAssessment originalSnapshot;

        // Create the original assessment.

        await using (var context = fixture.CreateContext())

        {

            var repository = new TniApplicationAssessmentRepository(context);

            originalSnapshot = TniApplicationAssessment.Create(

                applicationId,

                originalJson,

                "[]",

                originalFingerprint,

                policyVersion);

            var saved = await repository.AddOrGetExistingAsync(

                originalSnapshot);

            Assert.NotNull(saved);

            Assert.Equal(originalSnapshot.Id, saved.Id);

        }

        // Create a new assessment using changed evidence.

        await using (var context = fixture.CreateContext())

        {

            var repository = new TniApplicationAssessmentRepository(context);

            var updatedSnapshot = TniApplicationAssessment.Create(

                applicationId,

                updatedJson,

                """[{"documentId":"updated-document"}]""",

                updatedFingerprint,

                policyVersion);

            var saved = await repository.AddOrGetExistingAsync(

                updatedSnapshot);

            Assert.NotNull(saved);

            Assert.Equal(updatedSnapshot.Id, saved.Id);

            Assert.NotEqual(originalSnapshot.Id, saved.Id);

        }

        // Retrieve the original snapshot and verify it is unchanged.

        await using (var context = fixture.CreateContext())

        {

            var repository = new TniApplicationAssessmentRepository(context);

            var originalAfterUpdate = await repository.GetByIdAsync(

                originalSnapshot.Id);

            Assert.NotNull(originalAfterUpdate);

            Assert.Equal(

                originalJson,

                originalAfterUpdate.AssessmentJson);

            Assert.Equal(

                originalFingerprint,

                originalAfterUpdate.EvidenceFingerprint);

            Assert.Equal(

                policyVersion,

                originalAfterUpdate.PolicyVersion);

            // Verify assessment history contains both snapshots.

            var history = await repository.GetHistoryAsync(applicationId);

            Assert.Equal(2, history.Count);

            Assert.Contains(

                history,

                x => x.Id == originalSnapshot.Id);

            Assert.Contains(

                history,

                x => x.EvidenceFingerprint == updatedFingerprint);

        }

    }

}
