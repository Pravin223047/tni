using MediatR;
using TNI.Application.Abstractions.Identity;
using TNI.Application.Abstractions.Persistence;

namespace TNI.Application.Features.Applications.Queries.GetApplicationDocumentHistory;

public sealed class GetApplicationDocumentHistoryQueryHandler
    : IRequestHandler<
        GetApplicationDocumentHistoryQuery,
        IReadOnlyList<ApplicationDocumentHistoryItem>?>
{
    private readonly ITniApplicationRepository _applicationRepository;
    private readonly ITniApplicationDocumentRepository _documentRepository;
    private readonly ICurrentEmployeeService _currentEmployeeService;
    public GetApplicationDocumentHistoryQueryHandler(
        ITniApplicationRepository applicationRepository,
        ITniApplicationDocumentRepository documentRepository,
        ICurrentEmployeeService currentEmployeeService)
    {
        _applicationRepository = applicationRepository;
        _documentRepository = documentRepository;
        _currentEmployeeService = currentEmployeeService;
    }

    public async Task<IReadOnlyList<ApplicationDocumentHistoryItem>?> Handle(
        GetApplicationDocumentHistoryQuery request,
        CancellationToken cancellationToken)
    {
        var currentEmployee =
            await _currentEmployeeService.GetCurrentEmployeeAsync(
                cancellationToken);

        var application = await _applicationRepository.GetByIdAsync(
            request.ApplicationId,
            cancellationToken);

        if (application is null ||
            (!currentEmployee.IsExactAdmin && application.EmployeeUserId != currentEmployee.UserId))
        {
            return null;
        }

        var documents = await _documentRepository.GetByApplicationIdAsync(
            request.ApplicationId,
            cancellationToken);

        return documents
            .OrderBy(document => document.DocumentType)
            .ThenByDescending(document => document.VersionNumber)
            .Select(document => new ApplicationDocumentHistoryItem(
                document.Id,
                document.DocumentType,
                document.OriginalFileName,
                document.VersionNumber,
                document.VerificationStatus,
                document.IsCurrent,
                document.IsPendingReplacement,
                document.UploadedAt,
                document.UpdatedAt,
                document.VerifiedAt,
                document.SupersededAt,
                document.ReplacedByDocumentId
            ))
            .ToList();

    }

}
 