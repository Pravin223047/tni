using TNI.Blazor.Models.Hr;

namespace TNI.Blazor.Services.Hr;

/// <summary>
/// Evaluates the HR recovery button against the API's camelCase enum wire format.
/// Comparisons are deliberately case-insensitive because API enums are serialized as camelCase strings.
/// </summary>
public static class HrAssessmentRecoveryEligibility
{
    private static readonly string[] RequiredDocumentTypes =
    [
        "SponsorshipApprovalLetter",
        "BankStatement",
        "ExamPaymentReceipt",
        "ExamCertificate"
    ];

    public static bool CanRecover(HrClaimDetailsResponse? details)
    {
        if (details is null || details.Assessment is not null)
            return false;

        var status = details.Application.Status;
        if (!EqualsAny(status, "Submitted", "DocumentReviewRequired"))
            return false;

        return RequiredDocumentTypes.All(requiredType =>
            details.Documents.Any(document =>
                document.IsCurrent
                && EqualsValue(document.DocumentType, requiredType)
                && EqualsValue(document.VerificationStatus, "Verified")
                && document.IsAnalyzed));
    }

    private static bool EqualsAny(string? actual, params string[] expected) =>
        expected.Any(value => EqualsValue(actual, value));

    private static bool EqualsValue(string? actual, string expected) =>
        string.Equals(actual?.Trim(), expected, StringComparison.OrdinalIgnoreCase);
}
