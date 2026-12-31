using System.Security.Claims;

using System.Text.Json;

using Microsoft.AspNetCore.Authorization;

using Microsoft.AspNetCore.Mvc;

using TNI.Application.Abstractions.Persistence;

using TNI.Application.Features.Assessment.Models;

using TNI.Application.Features.Assessment.Services;

namespace TNI.API.Controllers;

[ApiController]

[Authorize]

[Route("api/applications/{applicationId:guid}/assessment")]

public sealed class ApplicationAssessmentsController : ControllerBase

{

    private static readonly JsonSerializerOptions JsonOptions = AssessmentJsonSerializerOptions.Create();

    private readonly IApplicationAssessmentService _assessmentService;

    private readonly ITniApplicationRepository _applicationRepository;

    private readonly ITniApplicationAssessmentRepository _assessmentRepository;

    public ApplicationAssessmentsController(

        IApplicationAssessmentService assessmentService,

        ITniApplicationRepository applicationRepository,

        ITniApplicationAssessmentRepository assessmentRepository)

    {

        _assessmentService = assessmentService;

        _applicationRepository = applicationRepository;

        _assessmentRepository = assessmentRepository;

    }

    /// <summary>

    /// Generates a policy and document assessment for an application.

    /// </summary>

    [HttpPost]

    [ProducesResponseType(StatusCodes.Status200OK)]

    [ProducesResponseType(StatusCodes.Status401Unauthorized)]

    [ProducesResponseType(StatusCodes.Status404NotFound)]

    [ProducesResponseType(StatusCodes.Status400BadRequest)]

    public async Task<IActionResult> Assess(

        Guid applicationId,

        CancellationToken cancellationToken)

    {

        try

        {

            var result = await _assessmentService.AssessAsync(

                applicationId,

                cancellationToken);

            return Ok(result);

        }

        catch (KeyNotFoundException)

        {

            return NotFound(new

            {

                message = "Application was not found."

            });

        }

        catch (ArgumentException exception)

        {

            return BadRequest(new

            {

                message = exception.Message

            });

        }

    }

    /// <summary>

    /// Retrieves the assessment history of an employee's application.

    /// </summary>

    [HttpGet("~/api/applications/{applicationId:guid}/assessments")]

    [ProducesResponseType(StatusCodes.Status200OK)]

    [ProducesResponseType(StatusCodes.Status401Unauthorized)]

    [ProducesResponseType(StatusCodes.Status404NotFound)]

    public async Task<IActionResult> GetAssessmentHistory(

        Guid applicationId,

        CancellationToken cancellationToken)

    {

        var employeeUserId = GetEmployeeUserId();

        if (employeeUserId is null)

        {

            return Unauthorized();

        }

        var application = await _applicationRepository.GetByIdAsync(

            applicationId,

            cancellationToken);

        if (application is null ||

            (!TNI.Domain.Policies.TniAdminPolicy.IsExactAdmin(User) && application.EmployeeUserId != employeeUserId.Value))

        {

            return NotFound(new

            {

                message = "Application was not found."

            });

        }

        var assessments = await _assessmentRepository.GetHistoryAsync(

            applicationId,

            cancellationToken);

        var result = assessments.Select(assessment => new

        {

            AssessmentId = assessment.Id,

            ApplicationId = assessment.ApplicationId,

            AssessedAt = assessment.AssessedAt,

            PolicyVersion = assessment.PolicyVersion

        });

        return Ok(result);

    }

    /// <summary>

    /// Retrieves one exact historical assessment without recalculating it.

    /// </summary>

    [HttpGet("~/api/applications/{applicationId:guid}/assessments/{assessmentId:guid}")]

    [ProducesResponseType(StatusCodes.Status200OK)]

    [ProducesResponseType(StatusCodes.Status401Unauthorized)]

    [ProducesResponseType(StatusCodes.Status404NotFound)]

    public async Task<IActionResult> GetAssessmentById(

        Guid applicationId,

        Guid assessmentId,

        CancellationToken cancellationToken)

    {

        var employeeUserId = GetEmployeeUserId();

        if (employeeUserId is null)

        {

            return Unauthorized();

        }

        var application = await _applicationRepository.GetByIdAsync(

            applicationId,

            cancellationToken);

        if (application is null ||

            (!TNI.Domain.Policies.TniAdminPolicy.IsExactAdmin(User) && application.EmployeeUserId != employeeUserId.Value))

        {

            return NotFound(new

            {

                message = "Application was not found."

            });

        }

        var assessment = await _assessmentRepository.GetByIdAsync(

            assessmentId,

            cancellationToken);

        if (assessment is null ||

            assessment.ApplicationId != applicationId)

        {

            return NotFound(new

            {

                message = "Assessment was not found."

            });

        }

        ApplicationAssessmentResult assessmentResult;

        try

        {

            assessmentResult =

                JsonSerializer.Deserialize<ApplicationAssessmentResult>(

                    assessment.AssessmentJson,

                    JsonOptions)

                ?? throw new JsonException("The saved assessment JSON is null.");

        }

        catch (JsonException)

        {

            return StatusCode(

                StatusCodes.Status500InternalServerError,

                new

                {

                    message = "The saved assessment could not be read."

                });

        }

        return Ok(new

        {

            AssessmentId = assessment.Id,

            ApplicationId = assessment.ApplicationId,

            AssessedAt = assessment.AssessedAt,

            PolicyVersion = assessment.PolicyVersion,

            Result = assessmentResult

        });

    }

    private Guid? GetEmployeeUserId()

    {

        var employeeUserId = User.FindFirstValue(

            ClaimTypes.NameIdentifier);

        if (Guid.TryParse(employeeUserId, out var userId))

        {

            return userId;

        }

        return null;

    }

}
