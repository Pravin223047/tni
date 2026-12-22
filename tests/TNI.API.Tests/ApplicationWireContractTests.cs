using System.Text.Json;
using TNI.Blazor.Models.Applications;

namespace TNI.API.Tests;

public sealed class ApplicationWireContractTests
{
    private static readonly JsonSerializerOptions ApiWireOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    public void Submitted_application_payload_with_documents_assessment_and_email_rows_deserializes_in_blazor()
    {
        const string detailsJson = """
        {"id":"632eed19-c0f7-49f7-98a0-873331b2ec95","applicationNumber":"TNI-20261222-846AC351802C46AC9317BC9A31356D76","status":"Submitted","certificationName":"Microsoft Certified: Agentic AI Business Solutions Architect Expert","provider":"Pearson VUE","examCode":"AB-100","category":"Certification","examDate":"2026-10-11T00:00:00","result":"Passed","approvedAmount":5741.00,"approvalReference":"AB-100-1102516","approvalDate":"2026-09-11T00:00:00","scholarshipNotes":"Approved sponsorship","originalExamFee":4865.00,"discountAmount":2432.50,"taxAmount":437.85,"actualAmountPaid":2870.35,"paymentNotes":null,"reviewerComments":null,"createdAt":"2026-12-22T09:00:00Z","updatedAt":"2026-12-22T09:05:00Z"}
        """;
        const string documentsJson = """
        [
          {"documentId":"10000000-0000-0000-0000-000000000001","documentType":"sponsorshipApprovalLetter","originalFileName":"sponsorship.pdf","versionNumber":1,"verificationStatus":"verified","isCurrent":true,"isPendingReplacement":false,"uploadedAt":"2026-12-22T09:01:00Z","updatedAt":"2026-12-22T09:01:00Z","verifiedAt":"2026-12-22T09:02:00Z"},
          {"documentId":"10000000-0000-0000-0000-000000000002","documentType":"bankStatement","originalFileName":"bank.jpg","versionNumber":1,"verificationStatus":"verified","isCurrent":true,"isPendingReplacement":false,"uploadedAt":"2026-12-22T09:01:00Z","updatedAt":"2026-12-22T09:01:00Z","verifiedAt":"2026-12-22T09:02:00Z"},
          {"documentId":"10000000-0000-0000-0000-000000000003","documentType":"examPaymentReceipt","originalFileName":"payment.pdf","versionNumber":1,"verificationStatus":"requiresReview","isCurrent":true,"isPendingReplacement":false,"uploadedAt":"2026-12-22T09:01:00Z","updatedAt":"2026-12-22T09:01:00Z","verifiedAt":null},
          {"documentId":"10000000-0000-0000-0000-000000000004","documentType":"examCertificate","originalFileName":"certificate.pdf","versionNumber":1,"verificationStatus":"verified","isCurrent":true,"isPendingReplacement":false,"uploadedAt":"2026-12-22T09:01:00Z","updatedAt":"2026-12-22T09:01:00Z","verifiedAt":"2026-12-22T09:02:00Z"}
        ]
        """;
        const string reviewJson = """
        {"applicationId":"632eed19-c0f7-49f7-98a0-873331b2ec95","submissionStatus":"DocumentsUploaded","documents":[{"documentId":"10000000-0000-0000-0000-000000000001","documentType":1,"fileName":"sponsorship.pdf","verificationStatus":"Verified","isAnalyzed":true}],"assessment":{"applicationId":"632eed19-c0f7-49f7-98a0-873331b2ec95","applicationNumber":"TNI-20261222-846AC351802C46AC9317BC9A31356D76","employeeId":"YASH-EMP-001","certificationName":"AB-100","documentsAnalyzed":4,"documentsMissing":0,"requiresManualReview":false,"isWithinPolicy":true,"policyEvaluation":{"isWithinPolicy":true,"requiresManualReview":false,"individualCost":2870.35,"retentionPeriodMonths":12,"retentionDecision":"Eligible","findings":[]},"findings":[{"code":"PAYMENT_MATCH","title":"Payment verified","description":"Payment matches bank statement","severity":"information"}]},"reportGenerationStatus":"Completed","dispatchStatus":"Queued","employeeEmailStatus":"Sent","employeeEmailSentAtUtc":"2026-12-22T09:10:00Z","hrEmailStatus":"Pending","hrEmailSentAtUtc":null,"dispatchWorkerEnabled":true,"traceId":"trace-test"}
        """;

        var details = JsonSerializer.Deserialize<ApplicationDetails>(detailsJson, ApiWireOptions);
        var documents = JsonSerializer.Deserialize<List<ApplicationDocumentItem>>(documentsJson, ApiWireOptions);
        var review = JsonSerializer.Deserialize<EmployeeReviewStatus>(reviewJson, ApiWireOptions);

        Assert.NotNull(details);
        Assert.Equal(2870.35m, details.ActualAmountPaid);
        Assert.NotNull(documents);
        Assert.Equal(4, documents.Count);
        Assert.Equal(1, documents[0].DocumentType);
        Assert.Equal(3, documents[0].VerificationStatus);
        Assert.Equal(5, documents[2].VerificationStatus);
        Assert.NotNull(review);
        Assert.Equal("Sent", review.EmployeeEmailStatus);
        Assert.Equal(AssessmentFindingSeverity.Information, review.Assessment!.Findings.Single().Severity);
    }

    [Fact]
    public void Document_contract_accepts_legacy_numeric_enum_values()
    {
        var document = JsonSerializer.Deserialize<ApplicationDocumentItem>(
            """{"documentId":"10000000-0000-0000-0000-000000000001","documentType":1,"originalFileName":"legacy.pdf","versionNumber":1,"verificationStatus":3,"isCurrent":true,"isPendingReplacement":false,"uploadedAt":"2026-12-22T09:01:00Z","updatedAt":"2026-12-22T09:01:00Z","verifiedAt":null}""",
            ApiWireOptions);
        Assert.NotNull(document);
        Assert.Equal(1, document.DocumentType);
        Assert.Equal(3, document.VerificationStatus);
    }
}
