using System.Text.Json;
using TNI.Application.Features.Assessment.Models;
using TNI.Application.Features.Policy.Models;
using TNI.Application.Features.Reports.Models;
using TNI.Domain.Entities;
using TNI.Infrastructure.Identity;
using TNI.Infrastructure.Persistence.Context;
using TNI.Infrastructure.Reports;
using TNI.Infrastructure.Tests.Persistence;

namespace TNI.Infrastructure.Tests.Reports;

public sealed class ApplicationReportDataProviderTests
{
    [Fact]
    public async Task GetEmployeeReportDataAsync_ShouldUsePersistedSnapshotAndHideInternalFindingIdentifiers()
    {
        await using var fixture = new TestDatabaseFixture();
        var (application, assessmentId, documentId) =
            await SeedAsync(fixture.Context);

        var provider = new ApplicationReportDataProvider(fixture.Context);

        var result = await provider.GetEmployeeReportDataAsync(assessmentId);

        Assert.Equal(application.Id, result.Application.ApplicationId);
        Assert.Equal(assessmentId, result.Application.AssessmentId);
        Assert.Equal("Synthetic Test Employee", result.Application.EmployeeName);
        Assert.Equal("TNI-REPORT-PROVIDER-001", result.Application.ApplicationNumber);
        // A Warning finding is adverse: the provider must not report the
        // claim as within policy even if an older snapshot said it was.
        Assert.False(result.IsWithinPolicy);
        Assert.Equal(2, result.DocumentsAnalyzed);
        Assert.Equal(1, result.DocumentsMissing);

        var finding = Assert.Single(result.Findings);
        Assert.Equal("Document completeness", finding.Category);
        Assert.Equal(
            AssessmentFindingSeverity.Warning,
            finding.Severity);

        // Employee DTO deliberately has no Code or DocumentId properties.
        Assert.DoesNotContain(
            typeof(EmployeeReportFindingData).GetProperties(),
            property => property.Name is "Code" or "DocumentId");

        Assert.DoesNotContain(
            result.Findings.Select(x => x.Message),
            message => message.Contains(documentId.ToString(), StringComparison.Ordinal));
    }

    [Fact]
    public async Task GetHrReportDataAsync_ShouldPreserveStructuredFindingsAndAdvisoryNotice()
    {
        await using var fixture = new TestDatabaseFixture();
        var (application, assessmentId, documentId) =
            await SeedAsync(fixture.Context);

        var provider = new ApplicationReportDataProvider(fixture.Context);

        var result = await provider.GetHrReportDataAsync(assessmentId);

        Assert.Equal(application.Id, result.Application.ApplicationId);
        Assert.Equal("YASH-INDIA-2025-REV2.1-POC-2", result.PolicyVersion);
        Assert.False(result.IsWithinPolicy);
        Assert.True(result.RequiresManualReview);

        var finding = Assert.Single(result.Findings);
        Assert.Equal("DOCUMENT_FIELD_MISSING", finding.Code);
        Assert.Equal(documentId, finding.DocumentId);
        Assert.Equal(
            AssessmentFindingSeverity.Warning,
            finding.Severity);

        var policyFinding = Assert.Single(result.PolicyFindings);
        Assert.Equal("POLICY-001", policyFinding.Code);
        Assert.Equal("Evidence review", policyFinding.Rule);

        Assert.Contains(
            "advisory only",
            result.DecisionAuthorityNotice,
            StringComparison.OrdinalIgnoreCase);
        Assert.Contains(
            "authorized HR reviewer",
            result.DecisionAuthorityNotice,
            StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task GetEmployeeReportDataAsync_WhenAssessmentDoesNotExist_ShouldThrowKeyNotFoundException()
    {
        await using var fixture = new TestDatabaseFixture();
        var provider = new ApplicationReportDataProvider(fixture.Context);

        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => provider.GetEmployeeReportDataAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task GetHrReportDataAsync_WhenAssessmentIdIsEmpty_ShouldThrowArgumentException()
    {
        await using var fixture = new TestDatabaseFixture();
        var provider = new ApplicationReportDataProvider(fixture.Context);

        await Assert.ThrowsAsync<ArgumentException>(
            () => provider.GetHrReportDataAsync(Guid.Empty));
    }

    [Fact]
    public async Task GetHrReportDataAsync_WhenSnapshotJsonIsInvalid_ShouldThrowInvalidOperationException()
    {
        await using var fixture = new TestDatabaseFixture();
        var (application, _, _) = await SeedAsync(fixture.Context);

        var invalidSnapshot = TniApplicationAssessment.Create(
            application.Id,
            "{invalid-json",
            "[]",
            Guid.NewGuid().ToString("N"),
            "TEST-POLICY");
        fixture.Context.TniApplicationAssessments.Add(invalidSnapshot);
        await fixture.Context.SaveChangesAsync();

        var provider = new ApplicationReportDataProvider(fixture.Context);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => provider.GetHrReportDataAsync(invalidSnapshot.Id));
    }

    [Fact]
    public async Task GetHrReportDataAsync_WhenSnapshotDoesNotMatchApplication_ShouldThrowInvalidOperationException()
    {
        await using var fixture = new TestDatabaseFixture();
        var (application, _, _) = await SeedAsync(fixture.Context);

        var mismatchedResult = new ApplicationAssessmentResult
        {
            ApplicationId = Guid.NewGuid(),
            ApplicationNumber = application.ApplicationNumber,
            EmployeeId = application.EmployeeId,
            IsWithinPolicy = true
        };

        var snapshot = TniApplicationAssessment.Create(
            application.Id,
            JsonSerializer.Serialize(
                mismatchedResult,
                new JsonSerializerOptions(JsonSerializerDefaults.Web)),
            "[]",
            Guid.NewGuid().ToString("N"),
            "TEST-POLICY");

        fixture.Context.TniApplicationAssessments.Add(snapshot);
        await fixture.Context.SaveChangesAsync();

        var provider = new ApplicationReportDataProvider(fixture.Context);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => provider.GetHrReportDataAsync(snapshot.Id));
    }

    private static async Task<(TniApplication Application, Guid AssessmentId, Guid DocumentId)>
        SeedAsync(TNIIntelligenceDbContext context)
    {
        var userId = Guid.NewGuid();
        var email = $"{userId:N}@example.test";

        context.Users.Add(new ApplicationUser
        {
            Id = userId,
            EmployeeId = "SYN-EMP-001",
            FullName = "Synthetic Test Employee",
            Email = email,
            NormalizedEmail = email.ToUpperInvariant(),
            UserName = email,
            NormalizedUserName = email.ToUpperInvariant(),
            EmailConfirmed = true,
            IsCompanyEmailVerified = true
        });
        await context.SaveChangesAsync();

        var application = TniApplication.Create(
            userId,
            "SYN-EMP-001",
            "TNI-REPORT-PROVIDER-001",
            "Synthetic Azure Certification",
            "Synthetic Provider",
            "SYN-101",
            "Cloud Computing",
            new DateTime(2026, 12, 1),
            "Passed",
            5000m,
            "SYN-SCH-001",
            new DateTime(2026, 11, 1),
            "Synthetic sponsorship notes",
            5000m,
            500m,
            0m,
            4500m,
            "Synthetic payment notes");

        context.TniApplications.Add(application);
        await context.SaveChangesAsync();

        var documentId = Guid.NewGuid();
        var assessmentResult = new ApplicationAssessmentResult
        {
            ApplicationId = application.Id,
            ApplicationNumber = application.ApplicationNumber,
            EmployeeId = application.EmployeeId,
            CertificationName = application.CertificationName,
            DocumentsAnalyzed = 2,
            DocumentsMissing = 1,
            IsWithinPolicy = true,
            RequiresManualReview = true,
            Findings =
            [
                new AssessmentFinding(
                    "DOCUMENT_FIELD_MISSING",
                    "Document completeness",
                    "A required field could not be verified.",
                    AssessmentFindingSeverity.Warning,
                    documentId)
            ],
            PolicyEvaluation = new PolicyEvaluationResult
            {
                IsWithinPolicy = true,
                RequiresManualReview = true,
                IndividualCost = 4500m,
                RetentionPeriodMonths = 6,
                RetentionDecision = "Review required",
                Findings =
                [
                    new PolicyFinding
                    {
                        Code = "POLICY-001",
                        Rule = "Evidence review",
                        Message = "Supporting evidence requires HR review.",
                        Severity = PolicyFindingSeverity.Warning
                    }
                ]
            }
        };

        var snapshot = TniApplicationAssessment.Create(
            application.Id,
            JsonSerializer.Serialize(
                assessmentResult,
                new JsonSerializerOptions(JsonSerializerDefaults.Web)),
            "[]",
            Guid.NewGuid().ToString("N"),
            "YASH-INDIA-2025-REV2.1-POC-2");

        context.TniApplicationAssessments.Add(snapshot);
        await context.SaveChangesAsync();

        return (application, snapshot.Id, documentId);
    }
}
