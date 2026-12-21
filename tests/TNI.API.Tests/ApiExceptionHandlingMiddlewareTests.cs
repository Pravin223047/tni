using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using TNI.API.Middleware;

namespace TNI.API.Tests;

public sealed class ApiExceptionHandlingMiddlewareTests
{
    [Fact]
    public async Task UnhandledException_ReturnsSafeProblemDetailsAndCorrelationId()
    {
        var context = new DefaultHttpContext();
        context.Request.Path = "/api/test";
        context.Response.Body = new MemoryStream();
        var middleware = new ApiExceptionHandlingMiddleware(
            _ => throw new InvalidOperationException("database password must never be returned"),
            NullLogger<ApiExceptionHandlingMiddleware>.Instance);

        await middleware.InvokeAsync(context);

        Assert.Equal(StatusCodes.Status500InternalServerError, context.Response.StatusCode);
        Assert.True(context.Response.Headers.ContainsKey("X-Correlation-ID"));
        var responseCorrelationId = context.Response.Headers["X-Correlation-ID"].ToString();
        Assert.False(string.IsNullOrWhiteSpace(responseCorrelationId));
        context.Response.Body.Position = 0;
        using var payload = await JsonDocument.ParseAsync(context.Response.Body);
        Assert.Equal("The request could not be completed.", payload.RootElement.GetProperty("title").GetString());
        Assert.DoesNotContain("database password", payload.RootElement.ToString(), StringComparison.OrdinalIgnoreCase);
        Assert.True(payload.RootElement.TryGetProperty("traceId", out _));
        Assert.Equal(responseCorrelationId, payload.RootElement.GetProperty("correlationId").GetString());
    }

    [Fact]
    public async Task SuccessfulRequest_PassesThroughAndAddsCorrelationId()
    {
        var context = new DefaultHttpContext();
        var middleware = new ApiExceptionHandlingMiddleware(
            http => { http.Response.StatusCode = StatusCodes.Status204NoContent; return Task.CompletedTask; },
            NullLogger<ApiExceptionHandlingMiddleware>.Instance);

        await middleware.InvokeAsync(context);

        Assert.Equal(StatusCodes.Status204NoContent, context.Response.StatusCode);
        Assert.True(context.Response.Headers.ContainsKey("X-Correlation-ID"));
    }
}
