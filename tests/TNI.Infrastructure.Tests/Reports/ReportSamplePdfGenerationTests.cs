using Microsoft.Extensions.Options;
using TNI.Application.Abstractions.Reports;
using TNI.Application.Features.Assessment.Models;
using TNI.Application.Features.Policy.Models;
using TNI.Application.Features.Reports.Models;
using TNI.Domain.Enums;
using TNI.Infrastructure.Configuration;
using TNI.Infrastructure.Reports;

namespace TNI.Infrastructure.Tests.Reports;

/// <summary>
/// Opt-in local visual sample generator. Set TNI_GENERATE_SAMPLE_REPORTS=true
/// before running this test. Output is written to repository-root artifacts/report-samples.
/// </summary>
public sealed class ReportSamplePdfGenerationTests
{
    [Fact]
    public async Task GenerateSyntheticEmployeeAndHrPdfs_WhenOptedIn_WritesLocalArtifacts()
    {
        if (!string.Equals(
                Environment.GetEnvironmentVariable("TNI_GENERATE_SAMPLE_REPORTS"),
                "true",
                StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;

        var provider = new SyntheticProvider();
        var generator = new ApplicationReportPdfGenerator(
            provider,
            Options.Create(new TniReportBrandingOptions
            {
                OrganizationName = "TNI Intelligence — Synthetic Sample",
                DepartmentName = "Learning & Development",
                FooterText = "Synthetic sample — not an employee record",
                AuthorizedSignatoryName = "Synthetic HR Reviewer",
                AuthorizedSignatoryTitle = "Sample Approval Authority",
                EmployeeClosingText = "This is a synthetic report generated for layout inspection."
            }));

        var employee = await generator.GenerateEmployeeReportAsync(provider.AssessmentId);
        var hr = await generator.GenerateHrReportAsync(provider.AssessmentId);

        var repositoryRoot = FindRepositoryRoot();
        var output = Path.Combine(repositoryRoot, "artifacts", "report-samples");
        Directory.CreateDirectory(output);
        await File.WriteAllBytesAsync(Path.Combine(output, "employee-sample.pdf"), employee);
        await File.WriteAllBytesAsync(Path.Combine(output, "hr-sample.pdf"), hr);
    }

    private static string FindRepositoryRoot()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null)
        {
            if (File.Exists(Path.Combine(current.FullName, "TNI.Intelligence.sln")))
                return current.FullName;
            current = current.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate TNI.Intelligence.sln from the test output directory.");
    }

    private sealed class SyntheticProvider : IApplicationReportDataProvider
    {
        public Guid AssessmentId { get; } = Guid.NewGuid();

        public Task<EmployeeApplicationReportData> GetEmployeeReportDataAsync(Guid id, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(new EmployeeApplicationReportData
            {
                Application = Application(),
                IsWithinPolicy = true,
                DocumentsAnalyzed = 4,
                DocumentsMissing = 0,
                Findings =
                [
                    new EmployeeReportFindingData(
                        "Document completeness",
                        "All synthetic supporting documents contain the required information.",
                        AssessmentFindingSeverity.Information)
                ]
            });
        }

        public Task<HrApplicationReportData> GetHrReportDataAsync(Guid id, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(new HrApplicationReportData
            {
                Application = Application(),
                PolicyVersion = "SYNTHETIC-POLICY-1.0",
                IsWithinPolicy = true,
                RequiresManualReview = true,
                DocumentsAnalyzed = 4,
                DocumentsMissing = 0,
                Findings =
                [
                    new ReportFindingData(
                        "SYNTHETIC-INTERNAL-001",
                        "Evidence review",
                        "Synthetic internal finding for layout inspection.",
                        AssessmentFindingSeverity.Warning,
                        Guid.NewGuid())
                ],
                PolicyFindings =
                [
                    new PolicyFindingReportData(
                        "SYNTHETIC-POLICY-001",
                        "Supporting evidence",
                        "Synthetic policy finding for HR layout inspection.",
                        PolicyFindingSeverity.Warning)
                ],
                IndividualCost = 1250m,
                RetentionPeriodMonths = 6,
                RetentionDecision = "Synthetic review required",
                DecisionAuthorityNotice =
                    "This AI-generated assessment is advisory only. It is not an approval or rejection. " +
                    "The final organizational decision must be made by an authorized HR reviewer."
            });
        }

        private static ApplicationReportData Application() => new()
        {
            ApplicationId = Guid.NewGuid(),
            AssessmentId = Guid.NewGuid(),
            ApplicationNumber = "SYNTHETIC-APP-0001",
            EmployeeId = "SYN-EMP-0001",
            EmployeeName = "Synthetic Employee",
            CertificationName = "Synthetic Cloud Certification",
            Provider = "Synthetic Provider",
            ExamCode = "SYN-101",
            ExamDate = new DateTime(2026, 12, 1),
            ApprovedAmount = 1500m,
            ActualAmountPaid = 1250m,
            AssessedAt = new DateTime(2026, 12, 2, 10, 0, 0, DateTimeKind.Utc)
        };
    }
}
