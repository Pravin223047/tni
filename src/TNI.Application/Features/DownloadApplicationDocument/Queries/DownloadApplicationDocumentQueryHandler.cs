using MediatR;
using TNI.Application.Abstractions.Identity;
using TNI.Application.Abstractions.Storage;
using TNI.Application.Abstractions.Persistence;

namespace TNI.Application.Features.DownloadApplicationDocument.Queries;

public sealed class DownloadApplicationDocumentQueryHandler
    : IRequestHandler<DownloadApplicationDocumentQuery, DocumentDownloadResult?>
{
    private readonly ITniApplicationRepository _applicationRepository;
    private readonly ITniApplicationDocumentRepository _documentRepository;
    private readonly ICurrentEmployeeService _currentEmployeeService;
    private readonly IDocumentStorageService _documentStorageService;

    public DownloadApplicationDocumentQueryHandler(
        ITniApplicationRepository applicationRepository,
        ITniApplicationDocumentRepository documentRepository,
        ICurrentEmployeeService currentEmployeeService,
        IDocumentStorageService documentStorageService)
    {
        _applicationRepository = applicationRepository;
        _documentRepository = documentRepository;
        _currentEmployeeService = currentEmployeeService;
        _documentStorageService = documentStorageService;
    }

    public async Task<DocumentDownloadResult?> Handle(
        DownloadApplicationDocumentQuery request,
        CancellationToken cancellationToken)
    {
        var employee =
            await _currentEmployeeService.GetCurrentEmployeeAsync(cancellationToken);

        var application =
            await _applicationRepository.GetByIdAsync(
                request.ApplicationId, cancellationToken);

        // Do not reveal whether another employee's application exists.

        if (application is null ||
            (!employee.IsExactAdmin && application.EmployeeUserId != employee.UserId))
        {
            return null;
        }

        var document =
            await _documentRepository.GetByIdAsync(
                request.DocumentId, cancellationToken);

        if (document is null ||
            document.ApplicationId != application.Id)
        {
            return null;
        }

        var content =
            await _documentStorageService.OpenReadAsync(
                document.StorageKey, cancellationToken);

        return new DocumentDownloadResult(
            content,
            document.ContentType,
            Path.GetFileName(document.OriginalFileName));
    }
}
 