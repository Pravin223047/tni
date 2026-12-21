using TNI.Domain.Entities;
using TNI.Domain.Enums;
namespace TNI.Domain.Tests.Entities;
public sealed class TniReportGenerationTests
{
 private static TniReportGeneration New() => TniReportGeneration.Create(Guid.NewGuid(), Guid.NewGuid(), TniReportType.Employee);
 [Fact] public void Create_StartsPending() { var x=New(); Assert.Equal(TniReportGenerationStatus.Pending,x.Status); Assert.Equal(0,x.AttemptCount); }
 [Fact] public void Processing_IncrementsAttempt() { var x=New(); x.MarkProcessing(); Assert.Equal(TniReportGenerationStatus.Processing,x.Status); Assert.Equal(1,x.AttemptCount); }
 [Fact] public void Failed_CanBeRetried() { var x=New(); x.MarkProcessing(); x.MarkFailed("BlobStorageFailed"); x.MarkProcessing(); Assert.Equal(2,x.AttemptCount); Assert.Equal(TniReportGenerationStatus.Processing,x.Status); }
 [Fact] public void Completed_IsTerminal() { var x=New(); x.MarkProcessing(); x.MarkCompleted(); Assert.Equal(TniReportGenerationStatus.Completed,x.Status); Assert.Throws<InvalidOperationException>(()=>x.MarkProcessing()); }
}
