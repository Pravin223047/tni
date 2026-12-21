using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TNI.Application.Abstractions.Persistence;
using TNI.Application.Abstractions.Reports;

namespace TNI.API.Controllers;

[ApiController]
[Authorize(Roles = "HRReviewer")]
[Route("api/development/report-dispatch")]
public sealed class DevelopmentReportDispatchController(
    IHostEnvironment environment,
    ITniApplicationAssessmentRepository assessments,
    IReportDispatchQueue queue) : ControllerBase
{
    [HttpPost("{assessmentId:guid}")]
    public async Task<IActionResult> Queue(Guid assessmentId, CancellationToken cancellationToken)
    {
        if (!environment.IsDevelopment()) return NotFound();

        var assessment = await assessments.GetByIdAsync(assessmentId, cancellationToken);
        if (assessment is null) return NotFound();

        await queue.EnqueueAsync(assessment.Id, assessment.ApplicationId, cancellationToken);
        return Accepted(new { assessmentId, status = "Queued" });
    }
}
