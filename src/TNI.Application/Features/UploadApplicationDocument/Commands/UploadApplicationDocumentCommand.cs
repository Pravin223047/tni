using MediatR;

using TNI.Domain.Enums;

namespace TNI.Application.Features.UploadApplicationDocument.Commands;

public sealed record UploadApplicationDocumentCommand(

    Guid ApplicationId,

    TniDocumentType DocumentType,

    string OriginalFileName,

    string ContentType,

    long FileSizeBytes,

    Stream Content,

    bool ConfirmReplacement = false

) : IRequest<Guid>;
 