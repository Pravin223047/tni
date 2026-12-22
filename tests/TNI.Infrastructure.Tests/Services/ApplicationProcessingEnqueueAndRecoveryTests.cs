using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using TNI.Application.Abstractions.Persistence;
using TNI.Application.Abstractions.Processing;
using TNI.Domain.Entities;
using TNI.Domain.Enums;
using TNI.Infrastructure.Persistence.Repositories;
using TNI.Infrastructure.Services.Submissions;
using TNI.Infrastructure.Tests.Persistence;

namespace TNI.Infrastructure.Tests.Services;

public sealed class ApplicationProcessingEnqueueAndRecoveryTests
{
    [Fact]
    public async Task SubmissionEnqueuer_WaitsForAllFourCurrentDocuments_ThenQueuesOnce()
    {
        await using var fixture = new TestDatabaseFixture();
        var application = await AddApplicationAsync(fixture.Context);
        var documentRepository = new TniApplicationDocumentRepository(fixture.Context);
        var jobRepository = new TniApplicationProcessingJobRepository(fixture.Context);
        var enqueuer = new ApplicationProcessingEnqueuer(documentRepository, jobRepository);

        await AddDocumentAsync(fixture.Context, application, TniDocumentType.SponsorshipApprovalLetter);
        Assert.False(await enqueuer.EnqueueWhenReadyAsync(application));
        await AddDocumentAsync(fixture.Context, application, TniDocumentType.BankStatement);
        await AddDocumentAsync(fixture.Context, application, TniDocumentType.ExamPaymentReceipt);
        await AddDocumentAsync(fixture.Context, application, TniDocumentType.ExamCertificate);

        Assert.True(await enqueuer.EnqueueWhenReadyAsync(application));
        Assert.True(await enqueuer.EnqueueWhenReadyAsync(application));
        Assert.Equal(1, fixture.Context.TniApplicationProcessingJobs.Count());
    }

    [Fact]
    public async Task RecoveryWorker_RecoversSubmittedAndDocumentReviewRequiredIdempotently()
    {
        await using var fixture = new TestDatabaseFixture();
        var submitted = await AddApplicationAsync(fixture.Context);
        var reviewRequired = await AddApplicationAsync(fixture.Context);
        reviewRequired.RequireDocumentReview();
        await fixture.Context.SaveChangesAsync();
        foreach (var app in new[] { submitted, reviewRequired })
            foreach (var type in RequiredTypes)
                await AddDocumentAsync(fixture.Context, app, type);

        var services = new ServiceCollection();
        services.AddScoped<ITniApplicationRepository>(_ => new TniApplicationRepository(fixture.Context));
        services.AddScoped<ITniApplicationProcessingJobRepository>(_ => new TniApplicationProcessingJobRepository(fixture.Context));
        await using var provider = services.BuildServiceProvider();
        var worker = new ApplicationProcessingBackfillWorker(provider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<ApplicationProcessingBackfillWorker>.Instance);

        await worker.ScanAsync(CancellationToken.None);
        await worker.ScanAsync(CancellationToken.None);

        Assert.Equal(2, fixture.Context.TniApplicationProcessingJobs.Count());
        Assert.Equal(2, fixture.Context.TniApplicationProcessingJobs.Select(x => x.ApplicationId).Distinct().Count());
    }

    [Fact]
    public async Task RecoveryWorker_DoesNotQueueClaimWithMissingDocuments()
    {
        await using var fixture = new TestDatabaseFixture();
        var application = await AddApplicationAsync(fixture.Context);
        await AddDocumentAsync(fixture.Context, application, TniDocumentType.SponsorshipApprovalLetter);

        var services = new ServiceCollection();
        services.AddScoped<ITniApplicationRepository>(_ => new TniApplicationRepository(fixture.Context));
        services.AddScoped<ITniApplicationProcessingJobRepository>(_ => new TniApplicationProcessingJobRepository(fixture.Context));
        await using var provider = services.BuildServiceProvider();
        var worker = new ApplicationProcessingBackfillWorker(provider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<ApplicationProcessingBackfillWorker>.Instance);

        await worker.ScanAsync(CancellationToken.None);

        Assert.Empty(fixture.Context.TniApplicationProcessingJobs);
    }

    private static readonly TniDocumentType[] RequiredTypes =
    [TniDocumentType.SponsorshipApprovalLetter, TniDocumentType.BankStatement,
     TniDocumentType.ExamPaymentReceipt, TniDocumentType.ExamCertificate];

    private static async Task<TniApplication> AddApplicationAsync(TNI.Infrastructure.Persistence.Context.TNIIntelligenceDbContext db)
    {
        var employeeUserId = Guid.NewGuid();
        // Identity EmployeeId is unique in the shared SQLite test database. Each
        // application fixture must therefore use a distinct employee identity.
        var employeeId = $"B2-{employeeUserId:N}";
        var application = TniApplication.Create(employeeUserId, employeeId, $"TNI-{Guid.NewGuid():N}", "AZ-204", "Microsoft", "AZ-204", "Cloud",
            new DateTime(2026, 12, 1), "Passed", 1000m, "SP-1", new DateTime(2026, 11, 1), null, 1000m, 0m, 0m, 1000m, null);
        var email = $"{employeeUserId:N}@example.com";
        db.Users.Add(new TNI.Infrastructure.Identity.ApplicationUser { Id = employeeUserId, EmployeeId = employeeId, FullName = "B2 Test",
            Email = email, NormalizedEmail = email.ToUpperInvariant(), UserName = email, NormalizedUserName = email.ToUpperInvariant(), EmailConfirmed = true, IsCompanyEmailVerified = true });
        db.TniApplications.Add(application);
        await db.SaveChangesAsync();
        return application;
    }

    private static async Task AddDocumentAsync(TNI.Infrastructure.Persistence.Context.TNIIntelligenceDbContext db,
        TniApplication application, TniDocumentType type)
    {
        db.TniApplicationDocuments.Add(TniApplicationDocument.Create(application.Id, application.EmployeeUserId, type,
            $"{type}.pdf", $"test/{application.Id:N}/{type}.pdf", new string('a', 64), "application/pdf", 100));
        await db.SaveChangesAsync();
    }
}
