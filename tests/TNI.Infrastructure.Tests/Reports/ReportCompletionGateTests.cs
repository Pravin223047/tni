using TNI.Domain.Enums;
using TNI.Infrastructure.Reports;

namespace TNI.Infrastructure.Tests.Reports;

public sealed class ReportCompletionGateTests
{
    [Fact]
    public void Gate_OpensOnlyWhenBothLifecycleRowsAndBothArtifactsAreComplete()
    {
        Assert.True(ReportCompletionGate.IsReady(
            true, true, [TniReportType.Employee, TniReportType.HR]));
    }

    [Theory]
    [InlineData(false, true, true, true)]
    [InlineData(true, false, true, true)]
    [InlineData(true, true, true, false)]
    [InlineData(true, true, false, true)]
    public void Gate_RemainsClosedWhenAnyReportIsIncomplete(
        bool employeeCompleted, bool hrCompleted, bool hasEmployee, bool hasHr)
    {
        var types = new List<TniReportType>();
        if (hasEmployee) types.Add(TniReportType.Employee);
        if (hasHr) types.Add(TniReportType.HR);

        Assert.False(ReportCompletionGate.IsReady(employeeCompleted, hrCompleted, types));
    }
}
