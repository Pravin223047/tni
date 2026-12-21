using MediatR;

namespace TNI.Application.Features.DownloadApplicationDocument.Queries;

public sealed record DownloadApplicationDocumentQuery
(
    Guid ApplicationId,
    Guid DocumentId
) : IRequest<DocumentDownloadResult?>;

public sealed record DocumentDownloadResult
(
    Stream Content,
    string ContentType,
    string FileName
);