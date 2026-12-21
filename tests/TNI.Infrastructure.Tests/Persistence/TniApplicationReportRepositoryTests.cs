using Microsoft.EntityFrameworkCore;

using TNI.Domain.Entities;

using TNI.Domain.Enums;

using TNI.Infrastructure.Identity;

using TNI.Infrastructure.Persistence.Repositories;

namespace TNI.Infrastructure.Tests.Persistence;

public sealed class TniApplicationReportRepositoryTests

{

    [Fact]

    public async Task AddAsync_ShouldPersistReport()

    {

        await using var fixture = new TestDatabaseFixture();

        var (application, assessment) =

            await CreateApplicationAndAssessmentAsync(fixture.Context);

        var repository = new TniApplicationReportRepository(

            fixture.Context);

        var report = CreateReport(

            application.Id,

            assessment.Id);

        await repository.AddAsync(report);

        await fixture.Context.SaveChangesAsync();

        var saved = await fixture.Context.TniApplicationReports

            .AsNoTracking()

            .SingleAsync(x => x.Id == report.Id);

        Assert.Equal(report.Id, saved.Id);

        Assert.Equal(application.Id, saved.ApplicationId);

        Assert.Equal(assessment.Id, saved.AssessmentId);

        Assert.Equal(TniReportType.Employee, saved.ReportType);

        Assert.Equal(report.StorageKey, saved.StorageKey);

        Assert.Equal(report.Sha256Hash, saved.Sha256Hash);

    }

    [Fact]

    public async Task GetByIdAsync_ShouldReturnMatchingReport()

    {

        await using var fixture = new TestDatabaseFixture();

        var (application, assessment) =

            await CreateApplicationAndAssessmentAsync(fixture.Context);

        var repository = new TniApplicationReportRepository(

            fixture.Context);

        var report = CreateReport(application.Id, assessment.Id);

        await repository.AddAsync(report);

        await fixture.Context.SaveChangesAsync();

        var result = await repository.GetByIdAsync(report.Id);

        Assert.NotNull(result);

        Assert.Equal(report.Id, result.Id);

        Assert.Equal(assessment.Id, result.AssessmentId);

    }

    [Fact]

    public async Task GetByApplicationIdAsync_ShouldReturnApplicationReports()

    {

        await using var fixture = new TestDatabaseFixture();

        var (application, assessment) =

            await CreateApplicationAndAssessmentAsync(fixture.Context);

        var repository = new TniApplicationReportRepository(

            fixture.Context);

        var employeeReport = CreateReport(

            application.Id,

            assessment.Id,

            TniReportType.Employee);

        var hrReport = CreateReport(

            application.Id,

            assessment.Id,

            TniReportType.HR);

        await repository.AddAsync(employeeReport);

        await repository.AddAsync(hrReport);

        await fixture.Context.SaveChangesAsync();

        var results = await repository.GetByApplicationIdAsync(

            application.Id);

        Assert.Equal(2, results.Count);

        Assert.Contains(

            results,

            x => x.Id == employeeReport.Id);

        Assert.Contains(

            results,

            x => x.Id == hrReport.Id);

    }

    [Fact]

    public async Task GetByAssessmentIdAsync_ShouldReturnAssessmentReports()

    {

        await using var fixture = new TestDatabaseFixture();

        var (application, assessment) =

            await CreateApplicationAndAssessmentAsync(fixture.Context);

        var repository = new TniApplicationReportRepository(

            fixture.Context);

        var report = CreateReport(

            application.Id,

            assessment.Id);

        await repository.AddAsync(report);

        await fixture.Context.SaveChangesAsync();

        var results = await repository.GetByAssessmentIdAsync(

            assessment.Id);

        Assert.Single(results);

        Assert.Equal(report.Id, results[0].Id);

    }

    [Fact]

    public async Task GetByApplicationIdAsync_ShouldReturnNewestFirst()

    {

        await using var fixture = new TestDatabaseFixture();

        var (application, assessment) =

            await CreateApplicationAndAssessmentAsync(fixture.Context);

        var repository = new TniApplicationReportRepository(

            fixture.Context);

        var olderReport = CreateReport(

            application.Id,

            assessment.Id);

        await repository.AddAsync(olderReport);

        await fixture.Context.SaveChangesAsync();

        await fixture.Context.TniApplicationReports

            .Where(x => x.Id == olderReport.Id)

            .ExecuteUpdateAsync(setters => setters

                .SetProperty(

                    x => x.GeneratedAt,

                    DateTime.UtcNow.AddMinutes(-5)));

        var newerReport = CreateReport(

            application.Id,

            assessment.Id);

        await repository.AddAsync(newerReport);

        await fixture.Context.SaveChangesAsync();

        var results = await repository.GetByApplicationIdAsync(

            application.Id);

        Assert.Equal(2, results.Count);

        Assert.Equal(newerReport.Id, results[0].Id);

        Assert.Equal(olderReport.Id, results[1].Id);

    }

    private static TniApplicationReport CreateReport(

        Guid applicationId,

        Guid assessmentId,

        TniReportType reportType = TniReportType.Employee)

    {

        return TniApplicationReport.Create(

            applicationId,

            assessmentId,

            reportType,

            $"documents/reports/{Guid.NewGuid():N}.pdf",

            102400,

            new string('a', 64));

    }

    private static async Task<(

        TniApplication Application,

        TniApplicationAssessment Assessment)>

        CreateApplicationAndAssessmentAsync(

            TNI.Infrastructure.Persistence.Context.TNIIntelligenceDbContext context)

    {

        var employeeUserId = Guid.NewGuid();

        var email = $"{employeeUserId:N}@example.com";

        context.Users.Add(new ApplicationUser

        {

            Id = employeeUserId,

            EmployeeId = $"EMP-{employeeUserId:N}"[..12],

            FullName = "Report Test Employee",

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

            $"TNI-REPORT-{Guid.NewGuid():N}",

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

        var assessment = TniApplicationAssessment.Create(

            application.Id,

            """{"isWithinPolicy":true,"requiresManualReview":false}""",

            "[]",

            Guid.NewGuid().ToString("N"),

            "YASH-INDIA-2025-REV2.1-POC-2");

        context.TniApplicationAssessments.Add(assessment);

        await context.SaveChangesAsync();

        return (application, assessment);

    }

}
