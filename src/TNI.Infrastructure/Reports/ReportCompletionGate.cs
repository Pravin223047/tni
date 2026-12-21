using TNI.Domain.Enums;

namespace TNI.Infrastructure.Reports;

public static class ReportCompletionGate
{
    public static bool IsReady(
        bool employeeGenerationCompleted,
        bool hrGenerationCompleted,
        IReadOnlyCollection<TniReportType> persistedReportTypes) =>
        employeeGenerationCompleted &&
        hrGenerationCompleted &&
        persistedReportTypes.Contains(TniReportType.Employee) &&
        persistedReportTypes.Contains(TniReportType.HR);
}
