using Microsoft.EntityFrameworkCore;
using TNI.Domain.Entities;
using TNI.Infrastructure.Identity;
using TNI.Infrastructure.Persistence.Context;
using TNI.Infrastructure.Persistence.Repositories;

namespace TNI.Infrastructure.Tests.Persistence;

public sealed class TniApplicationRepositoryTests
{
    [Fact]
    public async Task AddAsync_And_GetByIdAsync_ShouldReturnApplication()
    {
        // Arrange
        await using var fixture = new TestDatabaseFixture();
        var repository = new TniApplicationRepository(fixture.Context);
        var application = CreateApplication();
        await AddEmployeeAsync(fixture.Context, application.EmployeeUserId);
        // Act
        await repository.AddAsync(application);
        await fixture.Context.SaveChangesAsync();
        var result = await repository.GetByIdAsync(application.Id);
        // Assert
        Assert.NotNull(result);
        Assert.Equal(application.Id, result.Id);
        Assert.Equal(application.ApplicationNumber, result.ApplicationNumber);
        Assert.Equal(application.EmployeeUserId, result.EmployeeUserId);
    }

    [Fact]
    public async Task GetForEmployeeDetailsAsync_ReturnsApplicationWithoutEagerlyLoadingDocuments()
    {
        await using var fixture = new TestDatabaseFixture();
        var repository = new TniApplicationRepository(fixture.Context);
        var application = CreateApplication();
        await AddEmployeeAsync(fixture.Context, application.EmployeeUserId);
        await repository.AddAsync(application);
        await fixture.Context.SaveChangesAsync();

        var result = await repository.GetForEmployeeDetailsAsync(application.Id);

        Assert.NotNull(result);
        Assert.Equal(application.Id, result.Id);
        Assert.Equal(application.ApprovalReference, result.ApprovalReference);
        Assert.Empty(result.Documents);
    }

    [Fact]
    public async Task GetByApplicationNumberAsync_ShouldReturnMatchingApplication()
    {
        // Arrange
        await using var fixture = new TestDatabaseFixture();
        var repository = new TniApplicationRepository(fixture.Context);
        var application = CreateApplication();
        await AddEmployeeAsync(fixture.Context, application.EmployeeUserId);
        await repository.AddAsync(application);
        await fixture.Context.SaveChangesAsync();
        // Act
        var result = await repository.GetByApplicationNumberAsync(
            application.ApplicationNumber);
        // Assert
        Assert.NotNull(result);
        Assert.Equal(
            application.ApplicationNumber,
            result.ApplicationNumber);
    }

    [Fact]
    public async Task GetByEmployeeUserIdAsync_ShouldReturnEmployeeApplications()
    {
        // Arrange
        await using var fixture = new TestDatabaseFixture();
        var repository = new TniApplicationRepository(fixture.Context);
        var employeeUserId = Guid.NewGuid();
        var firstApplication = CreateApplication(
            employeeUserId,
            "TNI-2026-001");
        var secondApplication = CreateApplication(
            employeeUserId,
            "TNI-2026-002");
        await AddEmployeeAsync(fixture.Context, employeeUserId);
        await repository.AddAsync(firstApplication);
        await repository.AddAsync(secondApplication);
        await fixture.Context.SaveChangesAsync();
        // Act
        var results = await repository.GetByEmployeeUserIdAsync(
            employeeUserId);
        // Assert
        Assert.NotNull(results);
        Assert.Equal(2, results.Count);
        Assert.All(
            results,
            application =>
                Assert.Equal(employeeUserId, application.EmployeeUserId));
    }

    [Fact]

    public async Task GetByIdAsync_WhenApplicationDoesNotExist_ShouldReturnNull()
    {
        // Arrange
        await using var fixture = new TestDatabaseFixture();
        var repository = new TniApplicationRepository(fixture.Context);
        // Act
        var result = await repository.GetByIdAsync(Guid.NewGuid());
        // Assert
        Assert.Null(result);
    }

    [Fact]
    public async Task AddOrGetByIdempotencyAsync_RepeatedKey_ReturnsExistingApplication()
    {
        await using var fixture = new TestDatabaseFixture();
        var repository = new TniApplicationRepository(fixture.Context);
        var employeeId = Guid.NewGuid();
        var key = Guid.NewGuid();
        await AddEmployeeAsync(fixture.Context, employeeId);
        var first = CreateApplication(employeeId, "TNI-2026-IDEMP-001", key, new string('A', 64));
        var duplicate = CreateApplication(employeeId, "TNI-2026-IDEMP-002", key, new string('A', 64));

        var created = await repository.AddOrGetByIdempotencyAsync(first);
        var recovered = await repository.AddOrGetByIdempotencyAsync(duplicate);

        Assert.NotNull(created);
        Assert.NotNull(recovered);
        Assert.Equal(created.Id, recovered.Id);
        Assert.Equal(1, await fixture.Context.TniApplications.CountAsync(x => x.EmployeeUserId == employeeId));
    }

    [Fact]
    public async Task GetByEmployeeAndIdempotencyKeyAsync_DoesNotReturnAnotherEmployeesApplication()
    {
        await using var fixture = new TestDatabaseFixture();
        var repository = new TniApplicationRepository(fixture.Context);
        var employeeId = Guid.NewGuid();
        var key = Guid.NewGuid();
        await AddEmployeeAsync(fixture.Context, employeeId);
        var application = CreateApplication(employeeId, "TNI-2026-IDEMP-003", key, new string('B', 64));
        await repository.AddOrGetByIdempotencyAsync(application);

        var result = await repository.GetByEmployeeAndIdempotencyKeyAsync(Guid.NewGuid(), key);

        Assert.Null(result);
    }

    [Fact]
    public async Task GetStaleIncompleteSubmissionsAsync_ReturnsOnlyOldSubmittedApplications()
    {
        await using var fixture = new TestDatabaseFixture();
        var repository = new TniApplicationRepository(fixture.Context);
        var oldEmployeeId = Guid.NewGuid();
        var recentEmployeeId = Guid.NewGuid();
        await AddEmployeeAsync(fixture.Context, oldEmployeeId);
        await AddEmployeeAsync(fixture.Context, recentEmployeeId);

        var oldApplication = CreateApplication(oldEmployeeId, "TNI-2026-STALE-001");
        var recentApplication = CreateApplication(recentEmployeeId, "TNI-2026-RECENT-001");
        await repository.AddAsync(oldApplication);
        await repository.AddAsync(recentApplication);
        await fixture.Context.SaveChangesAsync();

        var cutoff = DateTime.UtcNow.AddHours(-1);
        await fixture.Context.TniApplications
            .Where(application => application.Id == oldApplication.Id)
            .ExecuteUpdateAsync(setters => setters.SetProperty(
                application => application.CreatedAt, DateTime.UtcNow.AddHours(-30)));

        var results = await repository.GetStaleIncompleteSubmissionsAsync(cutoff, 10);

        Assert.Single(results);
        Assert.Equal(oldApplication.Id, results[0].Id);
        Assert.Empty(results[0].Documents);
    }

    [Fact]
    public async Task GetStaleIncompleteSubmissionsAsync_RejectsInvalidBatchSize()
    {
        await using var fixture = new TestDatabaseFixture();
        var repository = new TniApplicationRepository(fixture.Context);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            repository.GetStaleIncompleteSubmissionsAsync(DateTime.UtcNow, 0));
    }

    private static TniApplication CreateApplication(
        Guid? employeeUserId = null,
        string applicationNumber = "TNI-2026-TEST-001",
        Guid? idempotencyKey = null,
        string? requestFingerprint = null)
    {
        return TniApplication.Create(
            employeeUserId ?? Guid.NewGuid(),
            "YASH-EMP-001",
            applicationNumber,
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
            "Partner discount applied",
            idempotencyKey,
            requestFingerprint);
    }

    private static async Task AddEmployeeAsync(
        TNIIntelligenceDbContext context,
        Guid employeeUserId)
    {
        var email = $"{employeeUserId:N}@example.com";

        context.Users.Add(new ApplicationUser
        {
            Id = employeeUserId,
            // EmployeeId is unique in the Identity test database. Derive it from
            // the user ID so multiple test employees can coexist in one fixture.
            EmployeeId = $"TEST-{employeeUserId:N}",
            FullName = "Test Employee",
            Email = email,
            NormalizedEmail = email.ToUpperInvariant(),
            UserName = email,
            NormalizedUserName = email.ToUpperInvariant(),
            EmailConfirmed = true,
            IsCompanyEmailVerified = true
        });

        await context.SaveChangesAsync();
    }

}
 