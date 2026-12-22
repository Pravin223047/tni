using System.Text.Json;
using TNI.Application.Features.Applications.Queries.GetEmployeeReviewStatus;
using TNI.Application.Features.Assessment.Models;
using TNI.Application.Features.Policy.Models;

namespace TNI.Application.Tests.Features.Assessment;

public sealed class AssessmentStatusJsonContractTests
{
    [Fact]
    public void EmployeeReviewStatus_AssessmentFindings_UsesCamelCaseSeverityStrings()
    {
        var status = CreateStatus();
        var json = JsonSerializer.Serialize(status, AssessmentJsonSerializerOptions.Create());

        using var document = JsonDocument.Parse(json);
        var severity = document.RootElement
            .GetProperty("assessment")
            .GetProperty("policyEvaluation")
            .GetProperty("findings")[0]
            .GetProperty("severity");

        Assert.Equal(JsonValueKind.String, severity.ValueKind);
        Assert.Equal("warning", severity.GetString());

        var roundTrip = JsonSerializer.Deserialize<EmployeeReviewStatus>(
            json, AssessmentJsonSerializerOptions.Create());

        Assert.NotNull(roundTrip?.Assessment);
        Assert.Equal(PolicyFindingSeverity.Warning,
            roundTrip.Assessment.PolicyEvaluation.Findings[0].Severity);
        Assert.Equal(AssessmentFindingSeverity.RequiresReview,
            roundTrip.Assessment.Findings[0].Severity);
    }

    [Fact]
    public void EmployeeReviewStatus_AssessmentFindings_AcceptsLegacyNumericSeverities()
    {
        const string legacyJson = """
        {
          "applicationId":"c6e7f5de-18b4-4d8a-9f44-2e9a3a7a3c01",
          "submissionStatus":"Submitted",
          "documents":[],
          "assessment":{
            "applicationId":"c6e7f5de-18b4-4d8a-9f44-2e9a3a7a3c01",
            "applicationNumber":"TNI-TEST-001",
            "employeeId":"TEST-001",
            "certificationName":"AZ-204",
            "documentsAnalyzed":4,
            "documentsMissing":0,
            "requiresManualReview":false,
            "isWithinPolicy":true,
            "policyEvaluation":{
              "isWithinPolicy":true,
              "requiresManualReview":false,
              "findings":[{"code":"POL-001","rule":"Evidence","message":"Evidence checked","severity":2}]
            },
            "findings":[{"code":"DOC-001","category":"Document","message":"Review evidence","severity":3}]
          },
          "reportGenerationStatus":"Completed",
          "dispatchStatus":"Completed",
          "employeeEmailStatus":"Sent",
          "employeeEmailSentAtUtc":null,
          "hrEmailStatus":"Sent",
          "hrEmailSentAtUtc":null,
          "dispatchWorkerEnabled":true,
          "traceId":null
        }
        """;

        var status = JsonSerializer.Deserialize<EmployeeReviewStatus>(
            legacyJson, AssessmentJsonSerializerOptions.Create());

        Assert.NotNull(status?.Assessment);
        Assert.Equal(PolicyFindingSeverity.Warning,
            status.Assessment.PolicyEvaluation.Findings[0].Severity);
        Assert.Equal(AssessmentFindingSeverity.RequiresReview,
            status.Assessment.Findings[0].Severity);
    }

    private static EmployeeReviewStatus CreateStatus()
    {
        var id = Guid.Parse("c6e7f5de-18b4-4d8a-9f44-2e9a3a7a3c01");
        var assessment = new ApplicationAssessmentResult
        {
            ApplicationId = id,
            ApplicationNumber = "TNI-TEST-001",
            EmployeeId = "TEST-001",
            CertificationName = "AZ-204",
            DocumentsAnalyzed = 4,
            IsWithinPolicy = true,
            PolicyEvaluation = new PolicyEvaluationResult
            {
                IsWithinPolicy = true,
                Findings =
                [
                    new PolicyFinding
                    {
                        Code = "POL-001",
                        Rule = "Evidence",
                        Message = "Evidence checked",
                        Severity = PolicyFindingSeverity.Warning
                    }
                ]
            },
            Findings =
            [
                new AssessmentFinding(
                    "DOC-001",
                    "Document",
                    "Review evidence",
                    AssessmentFindingSeverity.RequiresReview)
            ]
        };

        return new EmployeeReviewStatus(
            id, "Submitted", [], assessment, "Completed", "Completed",
            "Sent", DateTimeOffset.UtcNow, "Sent", DateTimeOffset.UtcNow,
            true, "test-trace");
    }
}
