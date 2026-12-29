using System.Text.Json;
using MediatR;
using TNI.Application.Abstractions.Identity;
using TNI.Application.Abstractions.Persistence;
using TNI.Application.Features.Assessment.Models;
using TNI.Application.Features.Applications.Queries.Shared;
using TNI.Domain.Enums;

namespace TNI.Application.Features.Applications.Queries.GetEmployeeReviewStatus;

public sealed class GetEmployeeReviewStatusQueryHandler(
    ICurrentEmployeeService currentEmployee,
    ITniApplicationRepository applications,
    ITniApplicationDocumentRepository documents,
    ITniDocumentExtractionRepository extractions,
    ITniApplicationAssessmentRepository assessments,
    ITniReportDispatchJobRepository dispatchJobs,
    ITniReportGenerationRepository generations,
    ITniApplicationReportRepository reports,
    ITniReportEmailDeliveryRepository deliveries)
    : IRequestHandler<GetEmployeeReviewStatusQuery, EmployeeReviewStatus?>
{
    private static readonly JsonSerializerOptions JsonOptions = AssessmentJsonSerializerOptions.Create();

    public async Task<EmployeeReviewStatus?> Handle(GetEmployeeReviewStatusQuery request, CancellationToken ct)
    {
        if (request.ApplicationId == Guid.Empty) return null;
        var employee = await currentEmployee.GetCurrentEmployeeAsync(ct);
        var application = await applications.GetByIdAsync(request.ApplicationId, ct);
        if (application is null || application.EmployeeUserId != employee.UserId) return null;

        var documentEntities = await documents.GetByApplicationIdAsync(request.ApplicationId, ct);
        var currentDocuments = ApplicationDocumentSelection.SelectVisible(documentEntities).ToArray();
        var documentStatuses = new List<EmployeeDocumentStatus>(currentDocuments.Length);
        foreach (var document in currentDocuments)
        {
            var extraction = await extractions.GetLatestByDocumentIdAsync(document.Id, ct);
            documentStatuses.Add(new EmployeeDocumentStatus(
                document.Id,
                (int)document.DocumentType,
                document.OriginalFileName,
                document.VerificationStatus.ToString(),
                extraction is not null));
        }

        var assessmentHistory = await assessments.GetHistoryAsync(request.ApplicationId, ct);
        var latestAssessment = assessmentHistory.OrderByDescending(x => x.AssessedAt).FirstOrDefault();
        ApplicationAssessmentResult? assessmentResult = null;
        if (latestAssessment is not null)
        {
            try { assessmentResult = JsonSerializer.Deserialize<ApplicationAssessmentResult>(latestAssessment.AssessmentJson, JsonOptions); }
            catch (JsonException) { assessmentResult = null; }
        }

        var generationStates = new List<string>();
        string dispatchStatus = "NotQueued";
        string employeeMailStatus = "Pending";
        string hrMailStatus = "Pending";
        DateTimeOffset? employeeSentAt = null;
        DateTimeOffset? hrSentAt = null;
        if (latestAssessment is not null)
        {
            var job = await dispatchJobs.GetByAssessmentIdAsync(latestAssessment.Id, ct);
            dispatchStatus = job?.Status.ToString() ?? "NotQueued";
            foreach (var type in Enum.GetValues<TniReportType>())
            {
                var generation = await generations.GetAsync(latestAssessment.Id, type, ct);
                generationStates.Add(generation?.Status.ToString() ?? "Pending");
            }
            var reportRows = await reports.GetByAssessmentIdAsync(latestAssessment.Id, ct);
            foreach (var report in reportRows)
            {
                var reportDeliveries = await deliveries.GetByReportIdAsync(report.Id, ct);
                foreach (var delivery in reportDeliveries)
                {
                    // Worst status wins: a later Sent row must never hide a
                    // Failed/pending delivery for the same audience.
                    if (delivery.ReportType == TniReportType.Employee)
                    {
                        employeeMailStatus = WorstStatus(employeeMailStatus, delivery.Status.ToString(), employeeSentAt is not null);
                        if (delivery.Status == TniReportEmailDeliveryStatus.Sent && delivery.SentAtUtc.HasValue) employeeSentAt = new DateTimeOffset(DateTime.SpecifyKind(delivery.SentAtUtc.Value, DateTimeKind.Utc));
                        if (employeeMailStatus != "Sent") employeeSentAt = null;
                    }
                    else if (delivery.ReportType == TniReportType.HR)
                    {
                        hrMailStatus = WorstStatus(hrMailStatus, delivery.Status.ToString(), hrSentAt is not null);
                        if (delivery.Status == TniReportEmailDeliveryStatus.Sent && delivery.SentAtUtc.HasValue) hrSentAt = new DateTimeOffset(DateTime.SpecifyKind(delivery.SentAtUtc.Value, DateTimeKind.Utc));
                        if (hrMailStatus != "Sent") hrSentAt = null;
                    }
                }
            }
        }

        var reportStatus = generationStates.Count == 0 ? "NotStarted" :
            generationStates.All(x => x == "Completed") ? "Completed" :
            generationStates.Any(x => x == "Failed") ? "Failed" :
            generationStates.Any(x => x == "Processing") ? "Processing" : "Pending";
        var submissionStatus = currentDocuments.Length == 0 ? "DocumentsRequired" :
            currentDocuments.Length < 4 ? "DocumentsIncomplete" :
            currentDocuments.All(x => x.VerificationStatus == DocumentVerificationStatus.Verified) ? "DocumentsVerified" :
            "DocumentsUploaded";

        var applicationStatusLabel = application.Status.GetEmployeeLabel();

        static string WorstStatus(string current, string next, bool currentWasSent)
        {
            static int Rank(string value) => value switch
            {
                "Failed" => 4, "Processing" => 3, "Pending" => 2, "Sent" => 1, _ => 0
            };
            if (!currentWasSent && current == "Pending" && next == "Sent") return "Sent";
            return Rank(next) >= Rank(current) ? next : current;
        }

        return new EmployeeReviewStatus(request.ApplicationId, submissionStatus, documentStatuses,
            assessmentResult, reportStatus, dispatchStatus, employeeMailStatus, employeeSentAt,
            hrMailStatus, hrSentAt, false, request.TraceId, application.Status.ToString(), applicationStatusLabel);
    }
}
