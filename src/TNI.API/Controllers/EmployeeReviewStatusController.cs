using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TNI.Application.Features.Applications.Queries.GetEmployeeReviewStatus;

namespace TNI.API.Controllers;

[ApiController]
[Authorize]
[Route("api/applications/{applicationId:guid}/review-status")]
public sealed class EmployeeReviewStatusController(ISender sender, IConfiguration configuration) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(EmployeeReviewStatus), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(Guid applicationId, CancellationToken ct)
    {
        var traceId = HttpContext.TraceIdentifier;
        var result = await sender.Send(new GetEmployeeReviewStatusQuery(applicationId, traceId), ct);
        if (result is null) return NotFound();
        return Ok(result with { DispatchWorkerEnabled = configuration.GetValue<bool>("ReportDispatch:Enabled") });
    }
}
