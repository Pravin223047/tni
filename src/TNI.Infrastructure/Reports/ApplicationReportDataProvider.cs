using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TNI.Application.Abstractions.Reports;
using TNI.Application.Features.Assessment.Models;
using TNI.Application.Features.Reports.Models;
using TNI.Infrastructure.Persistence.Context;

namespace TNI.Infrastructure.Reports;

/// <summary>
/// Loads the immutable persisted assessment snapshot and maps it to
/// audience-specific report data. This service does not invoke the assessment
/// engine, document extraction, policy evaluator, or any AI service.
/// </summary>
public sealed class ApplicationReportDataProvider
    : IApplicationReportDataProvider
{
    private static readonly JsonSerializerOptions JsonOptions = AssessmentJsonSerializerOptions.Create();

    private readonly TNIIntelligenceDbContext _context;

    public ApplicationReportDataProvider(TNIIntelligenceDbContext context)
    {
        _context = context;
    }

    public async Task<EmployeeApplicationReportData> GetEmployeeReportDataAsync(
        Guid assessmentId,
        CancellationToken cancellationToken = default)
    {
        var source = await LoadSourceAsync(assessmentId, cancellationToken);

        return new EmployeeApplicationReportData
        {
            Application = source.Application,
            IsWithinPolicy = IsPolicySafe(source.Assessment),
            RequiresManualReview = source.Assessment.RequiresManualReview,
            DocumentsAnalyzed = source.Assessment.DocumentsAnalyzed,
            DocumentsMissing = source.Assessment.DocumentsMissing,
            Findings = source.Assessment.Findings
                .Select(x => new EmployeeReportFindingData(
                    x.Category,
                    x.Message,
                    x.Severity))
                .ToArray()
        };
    }

    public async Task<HrApplicationReportData> GetHrReportDataAsync(
        Guid assessmentId,
        CancellationToken cancellationToken = default)
    {
        var source = await LoadSourceAsync(assessmentId, cancellationToken);
        var policy = source.Assessment.PolicyEvaluation;

        return new HrApplicationReportData
        {
            Application = source.Application,
            PolicyVersion = source.PolicyVersion,
            IsWithinPolicy = IsPolicySafe(source.Assessment),
            RequiresManualReview = source.Assessment.RequiresManualReview,
            DocumentsAnalyzed = source.Assessment.DocumentsAnalyzed,
            DocumentsMissing = source.Assessment.DocumentsMissing,
            Findings = source.Assessment.Findings
                .Select(x => new ReportFindingData(
                    x.Code,
                    x.Category,
                    x.Message,
                    x.Severity,
                    x.DocumentId))
                .ToArray(),
            PolicyFindings = policy.Findings
                .Select(x => new PolicyFindingReportData(
                    x.Code,
                    x.Rule,
                    x.Message,
                    x.Severity))
                .ToArray(),
            IndividualCost = policy.IndividualCost,
            RetentionPeriodMonths = policy.RetentionPeriodMonths,
            RetentionDecision = policy.RetentionDecision,
            DecisionAuthorityNotice =
                "This AI-generated assessment is advisory only. It is not an approval or rejection. " +
                "The final organizational decision must be made by an authorized HR reviewer."
        };
    }

    private async Task<ReportSource> LoadSourceAsync(
        Guid assessmentId,
        CancellationToken cancellationToken)
    {
        if (assessmentId == Guid.Empty)
        {
            throw new ArgumentException(
                "A valid assessment ID is required.",
                nameof(assessmentId));
        }

        // Load the exact persisted snapshot. Never call the assessment service here.
        var snapshot = await _context.TniApplicationAssessments
            .AsNoTracking()
            .SingleOrDefaultAsync(
                x => x.Id == assessmentId,
                cancellationToken);

        if (snapshot is null)
        {
            throw new KeyNotFoundException(
                "The requested assessment report was not found.");
        }

        var application = await _context.TniApplications
            .AsNoTracking()
            .SingleOrDefaultAsync(
                x => x.Id == snapshot.ApplicationId,
                cancellationToken);

        if (application is null)
        {
            throw new InvalidOperationException(
                "The application associated with the assessment could not be found.");
        }

        var employee = await _context.Users
            .AsNoTracking()
            .Where(x => x.Id == application.EmployeeUserId)
            .Select(x => new
            {
                x.EmployeeId,
                x.FullName
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (employee is null)
        {
            throw new InvalidOperationException(
                "The employee associated with the application could not be found.");
        }

        ApplicationAssessmentResult assessment;
        try
        {
            assessment =
                JsonSerializer.Deserialize<ApplicationAssessmentResult>(
                    snapshot.AssessmentJson,
                    JsonOptions)
                ?? throw new JsonException(
                    "The persisted assessment JSON was empty.");
        }
        catch (JsonException exception)
        {
            throw new InvalidOperationException(
                "The persisted assessment snapshot contains invalid report data.",
                exception);
        }

        if (employee.EmployeeId != application.EmployeeId ||
            assessment.ApplicationId != snapshot.ApplicationId ||
            assessment.ApplicationNumber != application.ApplicationNumber ||
            assessment.EmployeeId != application.EmployeeId)
        {
            throw new InvalidOperationException(
                "The persisted assessment snapshot does not match its application.");
        }

        var applicationData = new ApplicationReportData
        {
            ApplicationId = application.Id,
            AssessmentId = snapshot.Id,
            ApplicationNumber = application.ApplicationNumber,
            EmployeeId = application.EmployeeId,
            EmployeeName = employee.FullName,
            CertificationName = application.CertificationName,
            Provider = application.Provider,
            ExamCode = application.ExamCode,
            ExamDate = application.ExamDate,
            ApprovedAmount = application.ApprovedAmount,
            ActualAmountPaid = application.ActualAmountPaid,
            SponsorshipReferenceNumber = application.ApprovalReference,
            SponsorshipApprovalDate = application.ApprovalDate,
            AssessedAt = snapshot.AssessedAt
        };

        return new ReportSource(
            applicationData,
            assessment,
            snapshot.PolicyVersion);
    }


    private static bool IsPolicySafe(ApplicationAssessmentResult assessment) =>
        assessment.IsWithinPolicy && !assessment.RequiresManualReview &&
        assessment.DocumentsMissing == 0 &&
        assessment.Findings.All(x => x.Severity == AssessmentFindingSeverity.Information) &&
        assessment.PolicyEvaluation.Findings.All(x =>
            (int)x.Severity == (int)AssessmentFindingSeverity.Information);

    private sealed record ReportSource(
        ApplicationReportData Application,
        ApplicationAssessmentResult Assessment,
        string PolicyVersion);
}
