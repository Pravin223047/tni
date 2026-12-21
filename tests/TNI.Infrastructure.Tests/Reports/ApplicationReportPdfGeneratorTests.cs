using System.Text;
using Microsoft.Extensions.Options;
using QuestPDF.Infrastructure;
using TNI.Application.Abstractions.Reports;
using TNI.Application.Features.Assessment.Models;
using TNI.Application.Features.Policy.Models;
using TNI.Application.Features.Reports.Models;
using TNI.Infrastructure.Configuration;
using TNI.Infrastructure.Reports;

namespace TNI.Infrastructure.Tests.Reports;

public sealed class ApplicationReportPdfGeneratorTests
{
    public ApplicationReportPdfGeneratorTests()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

    [Fact]
    public async Task GenerateEmployeeReportAsync_ShouldGenerateValidPdf()
    {
        var provider = new StubReportDataProvider();
        var generator = CreateGenerator(provider);

        var pdf = await generator.GenerateEmployeeReportAsync(provider.AssessmentId);

        AssertValidPdf(pdf);
        Assert.True(provider.EmployeeRequested);
        Assert.False(provider.HrRequested);
    }

    [Fact]
    public async Task GenerateHrReportAsync_ShouldGenerateValidPdf()
    {
        var provider = new StubReportDataProvider();
        var generator = CreateGenerator(provider);

        var pdf = await generator.GenerateHrReportAsync(provider.AssessmentId);

        AssertValidPdf(pdf);
        Assert.True(provider.HrRequested);
        Assert.False(provider.EmployeeRequested);
    }

    [Fact]
    public async Task EmployeeAndHrReports_ShouldBeDifferentDocuments()
    {
        var provider = new StubReportDataProvider();
        var generator = CreateGenerator(provider);

        var employeePdf = await generator.GenerateEmployeeReportAsync(provider.AssessmentId);
        var hrPdf = await generator.GenerateHrReportAsync(provider.AssessmentId);

        AssertValidPdf(employeePdf);
        AssertValidPdf(hrPdf);
        Assert.NotEqual(
            Convert.ToBase64String(employeePdf),
            Convert.ToBase64String(hrPdf));
    }

    [Fact]
    public async Task GenerateEmployeeReportAsync_WhenAssessmentIsMissing_ShouldPropagateNotFound()
    {
        var provider = new StubReportDataProvider
        {
            EmployeeException = new KeyNotFoundException("Assessment not found.")
        };
        var generator = CreateGenerator(provider);

        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => generator.GenerateEmployeeReportAsync(provider.AssessmentId));
    }

    [Fact]
    public async Task GenerateHrReportAsync_WhenAssessmentIsMissing_ShouldPropagateNotFound()
    {
        var provider = new StubReportDataProvider
        {
            HrException = new KeyNotFoundException("Assessment not found.")
        };
        var generator = CreateGenerator(provider);

        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => generator.GenerateHrReportAsync(provider.AssessmentId));
    }

    [Fact]
    public async Task GenerateEmployeeReportAsync_WhenCancellationRequested_ShouldNotCallProvider()
    {
        var provider = new StubReportDataProvider();
        var generator = CreateGenerator(provider);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => generator.GenerateEmployeeReportAsync(
                provider.AssessmentId,
                cancellation.Token));

        Assert.False(provider.EmployeeRequested);
    }

    private static ApplicationReportPdfGenerator CreateGenerator(
        StubReportDataProvider provider) =>
        new(
            provider,
            Options.Create(new TniReportBrandingOptions
            {
                OrganizationName = "Synthetic TNI Organization",
                DepartmentName = "Synthetic Learning Team",
                AuthorizedSignatoryName = "[Synthetic Signatory]",
                AuthorizedSignatoryTitle = "[Synthetic HR Title]"
            }));

    private static void AssertValidPdf(byte[] pdf)
    {
        Assert.NotNull(pdf);
        Assert.True(pdf.Length > 500);
        Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(pdf, 0, 5));
        Assert.Contains(
            "%%EOF",
            Encoding.Latin1.GetString(pdf),
            StringComparison.Ordinal);
    }

    private sealed class StubReportDataProvider : IApplicationReportDataProvider
    {
        public Guid AssessmentId { get; } = Guid.NewGuid();

        public bool EmployeeRequested { get; private set; }

        public bool HrRequested { get; private set; }

        public Exception? EmployeeException { get; init; }

        public Exception? HrException { get; init; }

        public Task<EmployeeApplicationReportData> GetEmployeeReportDataAsync(
            Guid assessmentId,
            CancellationToken cancellationToken = default)
        {
            EmployeeRequested = true;
            if (EmployeeException is not null)
                throw EmployeeException;

            Assert.Equal(AssessmentId, assessmentId);
            cancellationToken.ThrowIfCancellationRequested();

            return Task.FromResult(new EmployeeApplicationReportData
            {
                Application = CreateApplication(),
                IsWithinPolicy = true,
                DocumentsAnalyzed = 3,
                DocumentsMissing = 0,
                Findings =
                [
                    new EmployeeReportFindingData(
                        "Document completeness",
                        "The submitted documents contain the required information.",
                        AssessmentFindingSeverity.Information)
                ]
            });
        }

        public Task<HrApplicationReportData> GetHrReportDataAsync(
            Guid assessmentId,
            CancellationToken cancellationToken = default)
        {
            HrRequested = true;
            if (HrException is not null)
                throw HrException;

            Assert.Equal(AssessmentId, assessmentId);
            cancellationToken.ThrowIfCancellationRequested();

            return Task.FromResult(new HrApplicationReportData
            {
                Application = CreateApplication(),
                PolicyVersion = "SYNTHETIC-POLICY-1",
                IsWithinPolicy = true,
                RequiresManualReview = true,
                DocumentsAnalyzed = 3,
                DocumentsMissing = 0,
                Findings =
                [
                    new ReportFindingData(
                        "SYNTHETIC-INTERNAL-CODE",
                        "Document completeness",
                        "Synthetic internal finding for HR review.",
                        AssessmentFindingSeverity.Warning,
                        Guid.NewGuid())
                ],
                PolicyFindings =
                [
                    new PolicyFindingReportData(
                        "SYNTHETIC-POLICY-CODE",
                        "Evidence validation",
                        "Synthetic policy finding for HR review.",
                        PolicyFindingSeverity.Warning)
                ],
                IndividualCost = 1250m,
                RetentionPeriodMonths = 6,
                RetentionDecision = "Synthetic review required",
                DecisionAuthorityNotice =
                    "This AI-generated assessment is advisory only. " +
                    "The final organizational decision must be made by an authorized HR reviewer."
            });
        }

        private static ApplicationReportData CreateApplication() => new()
        {
            ApplicationId = Guid.NewGuid(),
            AssessmentId = Guid.NewGuid(),
            ApplicationNumber = "SYNTHETIC-APP-001",
            EmployeeId = "SYN-EMP-001",
            EmployeeName = "Synthetic Employee",
            CertificationName = "Synthetic Cloud Certification",
            Provider = "Synthetic Provider",
            ExamCode = "SYN-100",
            ExamDate = new DateTime(2026, 12, 1),
            ApprovedAmount = 1500m,
            ActualAmountPaid = 1250m,
            AssessedAt = new DateTime(2026, 12, 2, 10, 0, 0, DateTimeKind.Utc)
        };
    }
}
