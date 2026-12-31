using Microsoft.EntityFrameworkCore;
using System.Text.Json;

using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TNI.Application.Features.CreateApplication.Commands;
using TNI.Application.Features.ResubmitApplication.Commands;

using System.Security.Claims;
using TNI.Application.Features.Applications.Queries.GetMyApplications;
using TNI.Application.Features.Applications.Queries.GetApplicationDetails;

using TNI.API.Models.Applications;
using TNI.Application.Features.UploadApplicationDocument.Commands;
using TNI.Application.Features.DownloadApplicationDocument.Queries;

using TNI.Application.Features.ActivateDocumentReplacement.Commands;
using TNI.Application.Features.CancelDocumentReplacement.Commands;

using TNI.Application.Features.Applications.Queries.GetApplicationDocumentHistory;

using TNI.Application.Features.Applications.Queries.GetApplicationDocuments;
using TNI.Application.Features.DocumentIntelligence.Commands.AnalyzeApplicationDocument;
using TNI.Application.Abstractions.Storage;

using TNI.Domain.Enums;

namespace TNI.API.Controllers;

[ApiController]
[Authorize]
[Route("api/applications")]
public sealed class ApplicationsController : ControllerBase
{
    private readonly ISender _sender;
    private readonly TNI.Application.Abstractions.Persistence.ITniApplicationRepository _applications;
    private readonly TNI.Infrastructure.Persistence.Context.TNIIntelligenceDbContext _db;

    public ApplicationsController(ISender sender, TNI.Application.Abstractions.Persistence.ITniApplicationRepository applications,
        TNI.Infrastructure.Persistence.Context.TNIIntelligenceDbContext db)
    {
        _sender = sender;
        _applications = applications;
        _db = db;
    }

    [HttpPost]
    public async Task<IActionResult> Create(
        [FromBody] CreateApplicationCommand command,
        CancellationToken cancellationToken)
    {
        try
        {
            var applicationId = await _sender.Send(
                command,
                cancellationToken);
            return StatusCode(
                StatusCodes.Status201Created,
                new
                {
                    Message = "Application submitted successfully.",
                    ApplicationId = applicationId
                });
        }
        catch (TNI.Application.Features.CreateApplication.Commands.IdempotencyKeyConflictException)
        {
            return Conflict(new ProblemDetails { Status = StatusCodes.Status409Conflict, Title = "Submission key conflict", Detail = "This submission key was already used with different details. Start a new claim or recover the saved claim." });
        }
        catch (ValidationException exception)
        {
            var errors = exception.Errors
                .GroupBy(error =>
                    JsonNamingPolicy.CamelCase.ConvertName(error.PropertyName))
                .ToDictionary(
                    group => group.Key,
                    group => group.Select(error => error.ErrorMessage).ToArray());

            var problem = new ValidationProblemDetails(errors)
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Request validation failed.",
                Detail = "Correct the fields listed in 'errors' and try again.",
                Instance = HttpContext.Request.Path
            };
            problem.Extensions["traceId"] = HttpContext.TraceIdentifier;

            return BadRequest(problem);
        }
    }

    [HttpPost("{applicationId:guid}/resubmit")]
    public async Task<IActionResult> Resubmit(Guid applicationId, CancellationToken cancellationToken)
    {
        try
        {
            await _sender.Send(new ResubmitApplicationCommand(applicationId), cancellationToken);
            return Ok(new { Message = "Application resubmitted. Processing will begin when all four current required documents are available." });
        }
        catch (KeyNotFoundException) { return NotFound(); }
        catch (UnauthorizedAccessException) { return Forbid(); }
        catch (InvalidOperationException exception)
        {
            return Conflict(new ProblemDetails { Status = StatusCodes.Status409Conflict, Title = "Application cannot be resubmitted", Detail = exception.Message });
        }
    }

    public sealed record ClaimCommentRequest(string Comment);

    [HttpPost("{applicationId:guid}/comments")]
    public async Task<IActionResult> AddComment(Guid applicationId, [FromBody] ClaimCommentRequest request, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
        var comment = request.Comment?.Trim();
        if (string.IsNullOrWhiteSpace(comment) || comment.Length > 2000)
            return BadRequest(new ProblemDetails { Title = "Comment is required and must not exceed 2000 characters.", Status = 400 });
        var application = await _db.TniApplications.SingleOrDefaultAsync(x => x.Id == applicationId, cancellationToken);
        if (application is null) return NotFound();
        if (application.EmployeeUserId != userId) return Forbid();
        _db.TniApplicationWorkflowEvents.Add(TNI.Domain.Entities.TniApplicationWorkflowEvent.Create(applicationId,
            "EmployeeComment", application.Status.ToString(), application.Status.ToString(), userId, "Employee", comment, HttpContext.TraceIdentifier));
        await _db.SaveChangesAsync(cancellationToken);
        return Ok(new { Message = "Comment added." });
    }

    [HttpGet("by-submission-key/{idempotencyKey:guid}")]
    public async Task<IActionResult> GetBySubmissionKey(Guid idempotencyKey, CancellationToken cancellationToken)
    {
        var employeeId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(employeeId, out var userId)) return Unauthorized();
        var application = await _applications.GetByEmployeeAndIdempotencyKeyAsync(userId, idempotencyKey, cancellationToken);
        return application is null ? NotFound() : Ok(new { applicationId = application.Id });
    }

    [HttpGet("my-applications")]
    public async Task<IActionResult> GetMyApplications(
        CancellationToken cancellationToken)
    {
        var employeeUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (!Guid.TryParse(employeeUserId, out var userId))
        {
            return Unauthorized();
        }

        var result = await _sender.Send(
            new GetMyApplicationsQuery(userId),
            cancellationToken);

        return Ok(result);
    }

    [Authorize]

    [HttpGet("{applicationId:guid}")]
    public async Task<IActionResult> GetApplicationDetails(
        Guid applicationId,
        CancellationToken cancellationToken)
    {
        var employeeUserId = User.FindFirstValue(
            ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(employeeUserId, out var userId))
        {
            return Unauthorized();
        }

        var result = await _sender.Send(
            new GetApplicationDetailsQuery(applicationId, userId, TNI.Domain.Policies.TniAdminPolicy.IsExactAdmin(User)),
            cancellationToken);

        if (result is null)
        {
            return NotFound(new
            {
                Message = "Application not found."
            });
        }

        return Ok(result);

    }

    [HttpGet("{applicationId:guid}/timeline")]
    public async Task<IActionResult> GetTimeline(Guid applicationId, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var employeeId))
            return Unauthorized();
        // Owner, or the exact Admin with full-application access.
        var isExactAdmin = TNI.Domain.Policies.TniAdminPolicy.IsExactAdmin(User);
        if (!await _db.TniApplications.AnyAsync(
                x => x.Id == applicationId && (isExactAdmin || x.EmployeeUserId == employeeId),
                cancellationToken))
            return NotFound();
        var rows = await _db.TniApplicationWorkflowEvents.AsNoTracking()
            .Where(x => x.ApplicationId == applicationId)
            .OrderBy(x => x.OccurredAtUtc)
            .Select(x => new { x.EventType, x.FromStatus, x.ToStatus, x.ActorRole, x.Remarks, x.OccurredAtUtc })
            .ToListAsync(cancellationToken);
        return Ok(rows);
    }

    [HttpPost("{applicationId:guid}/documents")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(11 * 1024 * 1024)]
    public async Task<IActionResult> UploadDocument(
        Guid applicationId,
        [FromForm] UploadApplicationDocumentRequest request,
        CancellationToken cancellationToken)
    {
        if (request.File is null || request.File.Length == 0)
        {
            return BadRequest(new
            {
                Message = "Please select a document to upload."
            });
        }

        if (request.File.Length > 10 * 1024 * 1024)
        {
            return BadRequest(new
            {
                Message = "Maximum document size allowed is 10 MB."
            });
        }

        if (!Enum.IsDefined(typeof(TniDocumentType), request.DocumentType))
        {
            return BadRequest(new
            {
                Message = "Invalid document type."
            });

        }

        await using var stream = request.File.OpenReadStream();

        var command = new UploadApplicationDocumentCommand(
            applicationId,
            request.DocumentType,
            Path.GetFileName(request.File.FileName),
            request.File.ContentType,
            request.File.Length,
            stream,
            request.ConfirmReplacement);

        var documentId = await _sender.Send(
            command,
            cancellationToken);
        return StatusCode(StatusCodes.Status201Created, new
        {
            Message = "Document uploaded successfully.",
            DocumentId = documentId,
            ApplicationId = applicationId,
            DocumentType = request.DocumentType
        });

    }

    [HttpGet("{applicationId:guid}/documents/{documentId:guid}/download")]
    public async Task<IActionResult> DownloadDocument(
        Guid applicationId,
        Guid documentId,
        CancellationToken cancellationToken)
    {
        DocumentDownloadResult? result;
        try
        {
            result = await _sender.Send(
                new DownloadApplicationDocumentQuery(
                    applicationId,
                    documentId),
                cancellationToken);
        }
        catch (DocumentStorageNotFoundException)
        {
            return DocumentStorageUnavailable();
        }

        if (result is null)
        {
            return NotFound(new
            {
                message = "Document not found."
            });
        }

        return File(
            result.Content,
            result.ContentType,
            result.FileName);
    }

    [HttpPost("{applicationId:guid}/documents/{documentId:guid}/activate")]

    public async Task<IActionResult> ActivateDocumentReplacement(
        Guid applicationId,
        Guid documentId,
        CancellationToken cancellationToken)
    {
        var result = await _sender.Send(
            new ActivateDocumentReplacementCommand(
                applicationId,
                documentId),
            cancellationToken);

        if (!result)
        {
            return BadRequest(new
            {
                Message = "Document replacement could not be activated."
            });
        }

        return Ok(new
        {
            Message = "Replacement document activated successfully.",
            ApplicationId = applicationId,
            DocumentId = documentId
        });
    }

    [HttpPost("{applicationId:guid}/documents/{documentId:guid}/cancel-replacement")]
    public async Task<IActionResult> CancelDocumentReplacement(
    Guid applicationId,
    Guid documentId,
    CancellationToken cancellationToken)
    {
        var result = await _sender.Send(
            new CancelDocumentReplacementCommand(
                applicationId,
                documentId),
            cancellationToken);
        if (!result)
        {
            return BadRequest(new
            {
                Message = "Document replacement could not be cancelled."
            });
        }
        return Ok(new
        {
            Message = "Document replacement cancelled successfully.",
            ApplicationId = applicationId,
            DocumentId = documentId
        });
    }

    [HttpGet("{applicationId:guid}/documents/history")]
    public async Task<IActionResult> GetDocumentHistory(
        Guid applicationId,
        CancellationToken cancellationToken)
    {
        var result = await _sender.Send(
            new GetApplicationDocumentHistoryQuery(applicationId),
            cancellationToken);

        if (result is null)
        {
            return NotFound();
        }

        return Ok(result);
    }

    [HttpGet("{applicationId:guid}/documents")]
    public async Task<IActionResult> GetApplicationDocuments(
        Guid applicationId,
        CancellationToken cancellationToken)
    {
        var result = await _sender.Send(
            new GetApplicationDocumentsQuery(applicationId),
            cancellationToken);

        if (result is null)
        {
            return NotFound();
        }

        var documentIds = result.Select(document => document.DocumentId).ToArray();
        var analyzedIds = await _db.TniDocumentExtractions.AsNoTracking()
            .Where(extraction => documentIds.Contains(extraction.DocumentId))
            .Select(extraction => extraction.DocumentId)
            .Distinct()
            .ToListAsync(cancellationToken);
        var analyzedSet = analyzedIds.ToHashSet();
        return Ok(result.Select(document => document with { IsAnalyzed = analyzedSet.Contains(document.DocumentId) }));
    }

    [HttpPost("{applicationId:guid}/documents/{documentId:guid}/analyze")]
    public async Task<IActionResult> AnalyzeDocument(
        Guid applicationId,
        Guid documentId,
        CancellationToken cancellationToken)
    {
        try
        {
            var result = await _sender.Send(
                new AnalyzeApplicationDocumentCommand(applicationId, documentId),
                cancellationToken);
            if (result is null)
            {
                return NotFound();
            }
            return Ok(result);
        }
        catch (DocumentStorageNotFoundException)
        {
            return DocumentStorageUnavailable();
        }
        catch (TNI.Application.Features.DocumentIntelligence.Commands.AnalyzeApplicationDocument.DocumentAnalysisInProgressException)
        {
            return Conflict(new ProblemDetails { Status = StatusCodes.Status409Conflict, Title = "Document analysis in progress", Detail = "This document is already being analyzed. Refresh the application status shortly." });
        }
    }

    private IActionResult DocumentStorageUnavailable()
    {
        var problem = new ProblemDetails
        {
            Status = StatusCodes.Status410Gone,
            Title = "Document file unavailable",
            Detail = "The stored document is no longer available. Upload a replacement document to continue.",
            Instance = HttpContext.Request.Path
        };
        problem.Extensions["traceId"] = HttpContext.TraceIdentifier;
        return StatusCode(StatusCodes.Status410Gone, problem);
    }
}
 