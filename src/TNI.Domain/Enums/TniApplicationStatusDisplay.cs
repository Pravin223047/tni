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
