using MediatR;
using TNI.Application.Abstractions.Identity;
using TNI.Application.Abstractions.Persistence;
using TNI.Domain.Enums;
using TNI.Application.Abstractions.Processing;
namespace TNI.Application.Features.CancelDocumentReplacement.Commands;
public sealed class CancelDocumentReplacementCommandHandler
   : IRequestHandler<CancelDocumentReplacementCommand, bool>
{
   private readonly ITniApplicationRepository _applicationRepository;
   private readonly ITniApplicationDocumentRepository _documentRepository;
   private readonly ICurrentEmployeeService _currentEmployeeService;
   private readonly IUnitOfWork _unitOfWork;
   private readonly IApplicationProcessingEnqueuer? _processingEnqueuer;
   public CancelDocumentReplacementCommandHandler(
       ITniApplicationRepository applicationRepository,
       ITniApplicationDocumentRepository documentRepository,
       ICurrentEmployeeService currentEmployeeService,
       IUnitOfWork unitOfWork,
       IApplicationProcessingEnqueuer? processingEnqueuer = null)
   {
       _applicationRepository = applicationRepository;
       _documentRepository = documentRepository;
       _currentEmployeeService = currentEmployeeService;
       _unitOfWork = unitOfWork;
       _processingEnqueuer = processingEnqueuer;
   }
   public async Task<bool> Handle(
       CancelDocumentReplacementCommand request,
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
       // 3. Verify application ownership.
       if (application.EmployeeUserId != employee.UserId)
       {
           throw new UnauthorizedAccessException(
               "You are not authorized to cancel replacements for this application.");
       }
       // 4. Prevent changes to completed applications.
       if (application.Status is TniApplicationStatus.Approved
           or TniApplicationStatus.Rejected)
       {
           throw new InvalidOperationException(
               "Document replacements cannot be cancelled for completed applications.");
       }
       // 5. Retrieve replacement document.
       var replacement =
           await _documentRepository.GetByIdAsync(
               request.DocumentId,
               cancellationToken);
       if (replacement is null
           || replacement.ApplicationId != application.Id)
       {
           throw new KeyNotFoundException(
               "Replacement document not found.");
       }
       // 6. Ensure this is a pending replacement.
       if (!replacement.IsPendingReplacement)
       {
           throw new InvalidOperationException(
               "This document is not a pending replacement or has already been cancelled.");
       }
       if (replacement.IsCurrent)
       {
           throw new InvalidOperationException(
               "The current document cannot be cancelled as a replacement.");
       }
       // 7. Ensure the original current document still exists.
       var currentDocument =
           await _documentRepository.GetCurrentByApplicationAndTypeAsync(
               application.Id,
               replacement.DocumentType,
               cancellationToken);
       if (currentDocument is null)
       {
           throw new InvalidOperationException(
               "The original current document could not be found. " +
               "The replacement cannot be cancelled automatically.");
       }
       // 8. Cancel replacement.
       replacement.CancelReplacement();
       await _unitOfWork.SaveChangesAsync(cancellationToken);
       if (_processingEnqueuer is not null)
           await _processingEnqueuer.EnqueueWhenReadyAsync(application, cancellationToken);
       return true;
   }
}