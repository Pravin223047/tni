using MediatR;
using TNI.Application.Abstractions.Identity;
using TNI.Application.Abstractions.Persistence;
using TNI.Application.Abstractions.Storage;
using TNI.Application.Abstractions.Documents;
using TNI.Domain.Entities;
using TNI.Domain.Enums;
using TNI.Application.Abstractions.Processing;
namespace TNI.Application.Features.UploadApplicationDocument.Commands;
public sealed class UploadApplicationDocumentCommandHandler
   : IRequestHandler<UploadApplicationDocumentCommand, Guid>
{
   private readonly ITniApplicationRepository _applicationRepository;
   private readonly ITniApplicationDocumentRepository _documentRepository;
   private readonly IUnitOfWork _unitOfWork;
   private readonly ICurrentEmployeeService _currentEmployeeService;
   private readonly IDocumentStorageService _documentStorageService;
   private readonly IDocumentContentValidator _documentContentValidator;
   private readonly IApplicationProcessingEnqueuer _processingEnqueuer;
   public UploadApplicationDocumentCommandHandler(
       ITniApplicationRepository applicationRepository,
       ITniApplicationDocumentRepository documentRepository,
       IUnitOfWork unitOfWork,
       ICurrentEmployeeService currentEmployeeService,
       IDocumentStorageService documentStorageService,
       IDocumentContentValidator documentContentValidator,
       IApplicationProcessingEnqueuer processingEnqueuer)
   {
       _applicationRepository = applicationRepository;
       _documentRepository = documentRepository;
       _unitOfWork = unitOfWork;
       _currentEmployeeService = currentEmployeeService;
       _documentStorageService = documentStorageService;
       _documentContentValidator = documentContentValidator;
       _processingEnqueuer = processingEnqueuer;
   }
   public async Task<Guid> Handle(
       UploadApplicationDocumentCommand request,
       CancellationToken cancellationToken)
   {
       // 1. Get authenticated employee.
       var employee =
           await _currentEmployeeService.GetCurrentEmployeeAsync(
               cancellationToken);
       // 2. Validate the application ID.
       if (request.ApplicationId == Guid.Empty)
       {
           throw new ArgumentException(
               "A valid application ID is required.");
       }
       // 3. Find application.
       var application =
           await _applicationRepository.GetByIdAsync(
               request.ApplicationId,
               cancellationToken);
       if (application is null)
       {
           throw new KeyNotFoundException(
               "Application not found.");
       }
       // 4. Verify application ownership.
       if (application.EmployeeUserId != employee.UserId)
       {
           throw new UnauthorizedAccessException(
               "You are not authorized to upload documents for this application.");
       }
       // 5. Prevent uploads to completed applications.
       if (application.Status is TniApplicationStatus.Approved
           or TniApplicationStatus.Rejected)
       {
           throw new InvalidOperationException(
               "Documents cannot be uploaded to an approved or rejected application.");
       }
       // 6. Validate document type.
       if (!Enum.IsDefined(typeof(TniDocumentType), request.DocumentType))
       {
           throw new ArgumentOutOfRangeException(
               nameof(request.DocumentType),
               "Invalid document type.");
       }
       // 7. Retrieve current document and version history.
       var currentDocument =
           await _documentRepository.GetCurrentByApplicationAndTypeAsync(
               request.ApplicationId,
               request.DocumentType,
               cancellationToken);
       var versions =
           await _documentRepository.GetVersionsByApplicationAndTypeAsync(
               request.ApplicationId,
               request.DocumentType,
               cancellationToken);
       // 8. Do not allow multiple simultaneous pending replacements.
       if (versions.Any(document => document.IsPendingReplacement))
       {
           throw new InvalidOperationException(
               "A replacement document is already pending verification. " +
               "Complete or cancel that replacement before uploading another.");
       }
       // 9. Determine whether this is a first upload or replacement.
       var isReplacement = currentDocument is not null;
       if (isReplacement && currentDocument!.VerificationStatus == DocumentVerificationStatus.Verified
           && !currentDocument.IsReplacementUnlocked)
           throw new InvalidOperationException("This document is verified and locked. Replacement is allowed only when HR unlocks this specific document type.");
       if (isReplacement && !request.ConfirmReplacement)
       {
           throw new InvalidOperationException(
               "A document of this type already exists. " +
               "Confirm replacement before uploading another version.");
       }
       // A history without a current document requires investigation.
       if (!isReplacement && versions.Count > 0)
       {
           throw new InvalidOperationException(
               "No current document exists, but document history was found. " +
               "Resolve the existing document versions before uploading.");
       }
       // A replacement confirmation is invalid for a first upload.
       if (!isReplacement && request.ConfirmReplacement)
       {
           throw new InvalidOperationException(
               "There is no existing document to replace.");
       }
       // 10. Calculate the next version number.
       var latestVersionNumber =
           await _documentRepository.GetLatestVersionNumberAsync(
               request.ApplicationId,
               request.DocumentType,
               cancellationToken);
       var nextVersionNumber = latestVersionNumber + 1;
       // 11. Validate stream.
       if (request.Content is null || !request.Content.CanRead)
       {
           throw new ArgumentException(
               "A readable document stream is required.");
       }
       // 12. Validate declared file size.
       if (request.FileSizeBytes <= 0
           || request.FileSizeBytes > TniApplicationDocument.MaxFileSizeBytes)
       {
           throw new ArgumentException(
               "Document size must be greater than zero and cannot exceed 10 MB.");
       }
       // 13. Validate extension, MIME type, file signature and actual size.
       await _documentContentValidator.ValidateAsync(
           request.Content,
           request.OriginalFileName,
           request.ContentType,
           request.FileSizeBytes,
           cancellationToken);
       // 14. Upload document to private Azure Blob Storage.
       var storedDocument = await _documentStorageService.SaveAsync(
           request.Content,
           TniApplicationDocument.MaxFileSizeBytes,
           cancellationToken);
       var metadataPersisted = false;
       try
       {
           var allDocuments = await _documentRepository.GetByApplicationIdAsync(request.ApplicationId, cancellationToken);
           var duplicate = allDocuments.FirstOrDefault(x =>
               (x.IsCurrent || x.IsPendingReplacement) &&
               x.DocumentType != request.DocumentType &&
               string.Equals(x.Sha256Hash, storedDocument.Sha256Hash, StringComparison.OrdinalIgnoreCase));
           if (duplicate is not null)
               throw new InvalidOperationException(
                   $"The same file is already uploaded as {duplicate.DocumentType}. Upload a different file for {request.DocumentType}; one file cannot be used for multiple document types.");
           var extension = Path.GetExtension(request.OriginalFileName).ToLowerInvariant();
           var exam = string.IsNullOrWhiteSpace(application.ExamCode) ? application.CertificationName : application.ExamCode;
           var safeExam = string.Join("_", exam.Split(Path.GetInvalidFileNameChars(), StringSplitOptions.RemoveEmptyEntries)).Replace(" ", "_").ToUpperInvariant();
           var canonicalFileName = request.DocumentType == TniDocumentType.SponsorshipApprovalLetter
               ? $"TNI_SPONSORSHIP_DOCUMENT_{application.EmployeeId}_{safeExam}{extension}"
               : $"TNI_{request.DocumentType}_{application.EmployeeId}_{safeExam}_V{nextVersionNumber}{extension}".ToUpperInvariant();
           TniApplicationDocument document;
           if (isReplacement)
           {
               // Create a pending replacement.
               // The previous document remains current.
               document = TniApplicationDocument.CreateReplacement(
                   request.ApplicationId,
                   employee.UserId,
                   request.DocumentType,
                   canonicalFileName,
                   storedDocument.StorageKey,
                   storedDocument.Sha256Hash,
                   request.ContentType,
                   storedDocument.FileSizeBytes,
                   nextVersionNumber);
           }
           else
           {
               // First upload: create Version 1 as the current document.
               document = TniApplicationDocument.Create(
                   request.ApplicationId,
                   employee.UserId,
                   request.DocumentType,
                   canonicalFileName,
                   storedDocument.StorageKey,
                   storedDocument.Sha256Hash,
                   request.ContentType,
                   storedDocument.FileSizeBytes);
           }
           // 15. Save document metadata.
           await _documentRepository.AddAsync(
               document,
               cancellationToken);
           await _unitOfWork.SaveChangesAsync(
               cancellationToken);
           metadataPersisted = true;

           if (isReplacement)
           {
               currentDocument!.ConsumeReplacementUnlock();
               // Latest version is visible immediately; reopen so verification,
               // analysis and assessment rerun automatically on it.
               application.ReopenForDocumentProcessing();
               await _unitOfWork.SaveChangesAsync(cancellationToken);
           }
           // Queue only after all required document types are persisted.
           await _processingEnqueuer.EnqueueWhenReadyAsync(application, cancellationToken);

           return document.Id;
       }
       catch (Exception operationException)
       {
           // 16. Clean up the uploaded blob if database persistence fails.
           if (!metadataPersisted)
           {
               try
               {
                   await _documentStorageService.DeleteAsync(
                       storedDocument.StorageKey,
                       CancellationToken.None);
               }
               catch (Exception cleanupException)
               {
                   throw new AggregateException(
                       "Document processing failed and the uploaded blob could not be removed.",
                       operationException,
                       cleanupException);
               }
           }
           throw;
       }
   }
}