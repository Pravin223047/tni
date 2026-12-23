using System.Text.Json.Serialization;
using TNI.Domain.Enums;

namespace TNI.Blazor.Models.Applications;

public sealed record DocumentUploadResponse(
    string Message,
    Guid DocumentId,
    Guid ApplicationId,
    [property: JsonConverter(typeof(JsonStringEnumConverter<TniDocumentType>))] TniDocumentType DocumentType);
