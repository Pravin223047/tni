using System.Diagnostics;
using FluentValidation;
using Microsoft.AspNetCore.Mvc;
using TNI.API.Infrastructure;

namespace TNI.API.Middleware;

public sealed class ApiExceptionHandlingMiddleware(RequestDelegate next, ILogger<ApiExceptionHandlingMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        var correlationId = context.Request.Headers.TryGetValue("X-Correlation-ID", out var supplied) &&
            Guid.TryParse(supplied.ToString(), out var parsed) ? parsed.ToString("N") : Guid.NewGuid().ToString("N");
        context.Response.Headers["X-Correlation-ID"] = correlationId;
        try
        {
            await next(context);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            logger.LogInformation("Request cancelled. CorrelationId={CorrelationId}", correlationId);
        }
        catch (ValidationException exception)
        {
            if (context.Response.HasStarted) throw;
            var traceId = Activity.Current?.TraceId.ToString() ?? context.TraceIdentifier;
            logger.LogInformation("Request validation failed. CorrelationId={CorrelationId} TraceId={TraceId}", correlationId, traceId);
            context.Response.Clear();
            context.Response.Headers["X-Correlation-ID"] = correlationId;
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            context.Response.ContentType = "application/problem+json";
            var errors = exception.Errors.GroupBy(x => x.PropertyName)
                .ToDictionary(x => x.Key, x => x.Select(y => y.ErrorMessage).Distinct().ToArray());
            var problem = new ValidationProblemDetails(errors)
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Request validation failed.",
                Detail = "Correct the highlighted fields and try again.",
                Instance = context.Request.Path
            };
            problem.Extensions["traceId"] = traceId;
            problem.Extensions["correlationId"] = correlationId;
            await context.Response.WriteAsJsonAsync(problem, cancellationToken: context.RequestAborted);
        }
        catch (KeyNotFoundException)
        {
            if (context.Response.HasStarted) throw;
            var traceId = Activity.Current?.TraceId.ToString() ?? context.TraceIdentifier;
            logger.LogInformation("Requested resource was not found. CorrelationId={CorrelationId} TraceId={TraceId}", correlationId, traceId);
            context.Response.Clear();
            context.Response.Headers["X-Correlation-ID"] = correlationId;
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            context.Response.ContentType = "application/problem+json";
            var problem = new ProblemDetails { Status = 404, Title = "Resource not found.", Detail = "The requested resource could not be found.", Instance = context.Request.Path };
            problem.Extensions["traceId"] = traceId;
            problem.Extensions["correlationId"] = correlationId;
            await context.Response.WriteAsJsonAsync(problem, cancellationToken: context.RequestAborted);
        }
        catch (Exception exception)
        {
            var traceId = Activity.Current?.TraceId.ToString() ?? context.TraceIdentifier;
            var isEnumerationSafeRecovery =
                HttpMethods.IsPost(context.Request.Method) &&
                (string.Equals(context.Request.Path.Value, "/api/auth/forgot-password", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(context.Request.Path.Value, "/api/auth/resend-verification", StringComparison.OrdinalIgnoreCase));

            if (isEnumerationSafeRecovery)
            {
                // Minimal middleware test contexts may not have a service provider.
                // Configuration is optional here; diagnostic formatting still redacts
                // email addresses and URLs when no provider is available.
                var configuration = context.RequestServices?.GetService<IConfiguration>();
                var safeDetails = AuthenticationEmailDiagnosticFormatter.Format(
                    exception,
                    configuration?["EmailSettings:Password"],
                    configuration?["EmailSettings:SenderEmail"]);
                logger.LogError(
                    "Unhandled authentication recovery exception. Generic response returned. ExceptionType={ExceptionType} Details={SanitizedExceptionDetails} CorrelationId={CorrelationId} TraceId={TraceId} Path={Path}",
                    exception.GetType().Name, safeDetails, correlationId, traceId, context.Request.Path.Value);
                if (context.Response.HasStarted) throw;
                context.Response.Clear();
                context.Response.Headers["X-Correlation-ID"] = correlationId;
                context.Response.Headers["Cache-Control"] = "no-store";
                context.Response.StatusCode = StatusCodes.Status200OK;
                await context.Response.WriteAsJsonAsync(new
                {
                    Message = "If an eligible account exists for that email address, instructions will be sent shortly."
                }, cancellationToken: context.RequestAborted);
                return;
            }

            logger.LogError(exception,
                "Unhandled API exception. ExceptionType={ExceptionType} CorrelationId={CorrelationId} TraceId={TraceId} Path={Path}",
                exception.GetType().Name, correlationId, traceId, context.Request.Path.Value);
            if (context.Response.HasStarted) throw;
            context.Response.Clear();
            context.Response.Headers["X-Correlation-ID"] = correlationId;
            context.Response.StatusCode = StatusCodes.Status500InternalServerError;
            context.Response.ContentType = "application/problem+json";
            var problem = new ProblemDetails
            {
                Status = StatusCodes.Status500InternalServerError,
                Title = "The request could not be completed.",
                Detail = "An unexpected error occurred. Use the reference ID when contacting support.",
                Instance = context.Request.Path
            };
            problem.Extensions["traceId"] = traceId;
            problem.Extensions["correlationId"] = correlationId;
            await context.Response.WriteAsJsonAsync(problem, cancellationToken: context.RequestAborted);
        }
    }
}
