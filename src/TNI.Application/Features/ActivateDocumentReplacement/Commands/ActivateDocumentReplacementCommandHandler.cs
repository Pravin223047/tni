using MediatR;

using TNI.Application.Abstractions.Identity;

using TNI.Application.Abstractions.Persistence;
using TNI.Application.Abstractions.Processing;

using TNI.Domain.Enums;

namespace TNI.Application.Features.ActivateDocumentReplacement.Commands;

public sealed class ActivateDocumentReplacementCommandHandler

    : IRequestHandler<ActivateDocumentReplacementCommand, bool>

{

    private readonly ITniApplicationRepository _applicationRepository;

    private readonly ITniApplicationDocumentRepository _documentRepository;

    private readonly ICurrentEmployeeService _currentEmployeeService;

    private readonly IUnitOfWork _unitOfWork;
    private readonly IApplicationProcessingEnqueuer _processingEnqueuer;

    public ActivateDocumentReplacementCommandHandler(

        ITniApplicationRepository applicationRepository,

        ITniApplicationDocumentRepository documentRepository,

        ICurrentEmployeeService currentEmployeeService,

        IUnitOfWork unitOfWork,
        IApplicationProcessingEnqueuer processingEnqueuer)

    {

        _applicationRepository = applicationRepository;

        _documentRepository = documentRepository;

        _currentEmployeeService = currentEmployeeService;

        _unitOfWork = unitOfWork;
        _processingEnqueuer = processingEnqueuer;

    }

    public async Task<bool> Handle(

        ActivateDocumentReplacementCommand request,

        CancellationToken cancellationToken)

    {

        // 1. Get authenticated employee.

        var employee =

            await _currentEmployeeService.GetCurrentEmployeeAsync(

                cancellationToken);

        // 2. Retrieve application.

        var application =

            await _applicationRepository.GetByIdAsync(

                request.ApplicationId,

                cancellationToken);

        if (application is null)

        {

            throw new KeyNotFoundException("Application not found.");

        }

        // 3. Verify ownership.

        if (application.EmployeeUserId != employee.UserId)

        {

            throw new UnauthorizedAccessException(

                "You are not authorized to replace documents for this application.");

        }

        // 4. Prevent changes to completed applications.

        if (application.Status is TniApplicationStatus.Approved

            or TniApplicationStatus.Rejected)

        {

            throw new InvalidOperationException(

                "Documents cannot be replaced for completed applications.");

        }

        // 5. Retrieve the pending replacement.

        var replacement =

            await _documentRepository.GetByIdAsync(

                request.ReplacementDocumentId,

                cancellationToken);

        if (replacement is null

            || replacement.ApplicationId != application.Id)

        {

            throw new KeyNotFoundException(

                "Replacement document not found.");

        }

        // 6. Verify replacement state.

        if (!replacement.IsPendingReplacement)

        {

            throw new InvalidOperationException(

                "The document is not a pending replacement.");

        }

        if (replacement.IsCurrent)

        {

            throw new InvalidOperationException(

                "The replacement document is already current.");

        }

        if (replacement.VerificationStatus

            != DocumentVerificationStatus.Verified)

        {

            throw new InvalidOperationException(

                "Only verified replacement documents can be activated.");

        }

        // 7. Retrieve the existing current document.

        var currentDocument =

            await _documentRepository.GetCurrentByApplicationAndTypeAsync(

                application.Id,

                replacement.DocumentType,

                cancellationToken);

        if (currentDocument is null)

        {

            throw new InvalidOperationException(

                "The existing current document could not be found.");

        }

        if (currentDocument.Id == replacement.Id)

        {

            throw new InvalidOperationException(

                "A document cannot replace itself.");

        }

        // 8. Supersede old document and activate replacement

        // within one database transaction.

        await _unitOfWork.ExecuteInTransactionAsync(

            async token =>

            {

                // First release the unique current-document index.

                currentDocument.MarkAsSuperseded(replacement.Id);

                await _unitOfWork.SaveChangesAsync(token);

                // Then activate the verified replacement.

                replacement.ActivateReplacement();
                application.ReopenForDocumentProcessing();

                await _unitOfWork.SaveChangesAsync(token);

            },

            cancellationToken);

        await _processingEnqueuer.EnqueueWhenReadyAsync(application, cancellationToken);
        return true;

    }

}
 