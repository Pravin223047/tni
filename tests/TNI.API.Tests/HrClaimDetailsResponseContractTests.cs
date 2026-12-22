using System.Text.Json;
using System.Text.Json.Serialization;
using TNI.Blazor.Models.Hr;

namespace TNI.API.Tests;

public sealed class HrClaimDetailsResponseContractTests
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    [Fact]
    public void DetailsResponse_DeserializesApplicationDocumentsAssessmentAndTimeline()
    {
        const string json = """
        {
          "application": {
            "id": "11111111-1111-1111-1111-111111111111",
            "applicationNumber": "AB-100",
            "status": "documentReviewRequired",
            "statusLabel": "Document Review Required",
            "employeeId": "EMP-100",
            "fullName": "Test Employee",
            "email": "employee@yash.com",
            "certificationName": "Azure Certification",
            "actualAmountPaid": 12500.00,
            "rowVersion": "AQID"
          },
          "documents": [
            {
              "id": "22222222-2222-2222-2222-222222222222",
              "documentType": "paymentReceipt",
              "originalFileName": "receipt.pdf",
              "contentType": "application/pdf",
              "fileSizeBytes": 1024,
              "verificationStatus": "requiresReview",
              "isCurrent": true,
              "versionNumber": 1
            }
          ],
          "assessment": {
            "assessmentJson": "{\"decision\":\"review\"}",
            "policyVersion": "2026.1",
            "assessedAt": "2026-12-22T10:00:00Z"
          },
          "timeline": [
            {
              "eventType": "Submitted",
              "fromStatus": "Draft",
              "toStatus": "Submitted",
              "actorRole": "Employee",
              "remarks": "Submitted for review",
              "occurredAtUtc": "2026-12-22T09:00:00Z"
            }
          ]
        }
        """;

        var result = JsonSerializer.Deserialize<HrClaimDetailsResponse>(json, Options);

        Assert.NotNull(result);
        Assert.Equal("AB-100", result.Application.ApplicationNumber);
        Assert.Equal("Test Employee", result.Application.FullName);
        Assert.Single(result.Documents);
        Assert.Equal("requiresReview", result.Documents[0].VerificationStatus);
        Assert.NotNull(result.Assessment);
        Assert.Contains("review", result.Assessment.AssessmentJson, StringComparison.Ordinal);
        Assert.Single(result.Timeline);
        Assert.Equal("Submitted", result.Timeline[0].EventType);
    }
}
