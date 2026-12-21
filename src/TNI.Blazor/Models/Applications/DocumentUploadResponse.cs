namespace TNI.Blazor.Models.Applications;

public sealed record DocumentUploadResponse(
    string Message,
    Guid DocumentId,
    Guid ApplicationId,
    int DocumentType);
