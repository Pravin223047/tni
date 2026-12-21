using System.Net;

namespace TNI.Blazor.Services.Authentication;

public sealed class ApiRequestException(HttpStatusCode statusCode, string userMessage, string? traceId = null)
    : Exception(userMessage)
{
    public HttpStatusCode StatusCode { get; } = statusCode;
    public string UserMessage { get; } = userMessage;
    public string? TraceId { get; } = traceId;
}
