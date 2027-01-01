namespace TNI.Domain.Enums;

public static class TniApplicationStatusDisplay
{
    public static string GetHrLabel(this TniApplicationStatus status) => status switch
    {
        TniApplicationStatus.DocumentReviewRequired => "Manual document verification required",
        TniApplicationStatus.Submitted => "Submitted",
        TniApplicationStatus.UnderReview => "Under HR review",
        TniApplicationStatus.InformationRequested => "Information requested",
        TniApplicationStatus.Approved => "Approved",
        TniApplicationStatus.Rejected => "Rejected",
        _ => status.ToString()
    };

    // Admin lists/badges show final decisions as closed; free-text
    // search must match that visible label, not only the enum name
    // (searching "Closed" returned 0 while Approved — Closed and
    // Rejected — Closed claims were on screen).
    public static string GetAdminLabel(this TniApplicationStatus status) => status switch
    {
        TniApplicationStatus.Approved => "Approved — Closed",
        TniApplicationStatus.Rejected => "Rejected — Closed",
        TniApplicationStatus.UnderReview => "Under Review",
        TniApplicationStatus.InformationRequested => "Information Requested",
        TniApplicationStatus.DocumentReviewRequired => "Document Review Required",
        _ => status.ToString()
    };

    // One search token against every name a status is shown by:
    // enum name (compact, so UnderReview/under-review both hit),
    // Admin label ("Closed") and HR label ("Manual document
    // verification required").
    public static bool MatchesSearchToken(this TniApplicationStatus status, string token) =>
        status.ToString().Contains(token.Replace("-", ""), StringComparison.OrdinalIgnoreCase)
        || status.GetAdminLabel().Contains(token, StringComparison.OrdinalIgnoreCase)
        || status.GetHrLabel().Contains(token, StringComparison.OrdinalIgnoreCase);

    public static string GetEmployeeLabel(this TniApplicationStatus status) => status switch
    {
        TniApplicationStatus.DocumentReviewRequired => "Manual document verification is in progress. No action is needed from you; HR will review the document.",
        TniApplicationStatus.Submitted => "Submitted",
        TniApplicationStatus.UnderReview => "Under HR review",
        TniApplicationStatus.InformationRequested => "Information requested — action is required from you.",
        TniApplicationStatus.Approved => "Approved",
        TniApplicationStatus.Rejected => "Rejected",
        _ => status.ToString()
    };
}
