using Microsoft.EntityFrameworkCore;
using TNI.Application.Abstractions.Persistence;
using TNI.Domain.Entities;
using TNI.Domain.Enums;
using TNI.Infrastructure.Persistence.Context;
namespace TNI.Infrastructure.Persistence.Repositories;
public sealed class TniReportGenerationRepository(TNIIntelligenceDbContext db) : ITniReportGenerationRepository
{
 public async Task<TniReportGeneration> GetOrCreateAsync(Guid applicationId, Guid assessmentId, TniReportType reportType, CancellationToken ct = default)
 {
  var row = await db.TniReportGenerations.SingleOrDefaultAsync(x => x.AssessmentId == assessmentId && x.ReportType == reportType, ct);
  if (row != null) return row;
  var created = TniReportGeneration.Create(applicationId, assessmentId, reportType); db.TniReportGenerations.Add(created);
  try { await db.SaveChangesAsync(ct); return created; }
  catch (DbUpdateException) { db.Entry(created).State = EntityState.Detached; var winner = await db.TniReportGenerations.SingleOrDefaultAsync(x => x.AssessmentId == assessmentId && x.ReportType == reportType, ct); if (winner != null) return winner; throw; }
 }
 // One SQL UPDATE is the claim. Only one concurrent worker can change Pending/Failed to Processing.
 public async Task<bool> TryClaimAsync(Guid id, CancellationToken ct = default)
 {
  var now = DateTime.UtcNow;
  var changed = await db.TniReportGenerations.Where(x => x.Id == id && (x.Status == TniReportGenerationStatus.Pending || x.Status == TniReportGenerationStatus.Failed))
   .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.Status, TniReportGenerationStatus.Processing).SetProperty(x => x.AttemptCount, x => x.AttemptCount + 1).SetProperty(x => x.UpdatedAtUtc, now).SetProperty(x => x.LastErrorCode, (string?)null), ct);
  return changed == 1;
 }
 public async Task MarkCompletedAsync(Guid id, CancellationToken ct = default)
 {
  var now = DateTime.UtcNow; var changed = await db.TniReportGenerations.Where(x => x.Id == id && x.Status == TniReportGenerationStatus.Processing)
   .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, TniReportGenerationStatus.Completed).SetProperty(x => x.CompletedAtUtc, now).SetProperty(x => x.UpdatedAtUtc, now), ct);
  if (changed != 1) throw new InvalidOperationException("Report generation is not in Processing state.");
 }
 public async Task MarkFailedAsync(Guid id, string errorCode, CancellationToken ct = default)
 {
  if (string.IsNullOrWhiteSpace(errorCode)) throw new ArgumentException("Error code is required.", nameof(errorCode));
  var code = errorCode[..Math.Min(errorCode.Length, 80)]; var now = DateTime.UtcNow;
  await db.TniReportGenerations.Where(x => x.Id == id && x.Status == TniReportGenerationStatus.Processing)
   .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, TniReportGenerationStatus.Failed).SetProperty(x => x.LastErrorCode, code).SetProperty(x => x.UpdatedAtUtc, now), ct);
 }
 public Task<TniReportGeneration?> GetAsync(Guid assessmentId, TniReportType reportType, CancellationToken ct = default) => db.TniReportGenerations.AsNoTracking().SingleOrDefaultAsync(x => x.AssessmentId == assessmentId && x.ReportType == reportType, ct);
}
