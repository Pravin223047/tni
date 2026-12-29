using MediatR;
using Microsoft.Extensions.Logging;
using TNI.Application.Features.DocumentVerification;
using TNI.Application.Abstractions.Identity;
using TNI.Application.Abstractions.Persistence;
using TNI.Application.Abstractions.Verification;
using TNI.Domain.Enums;
namespace TNI.Application.Features.DocumentVerification.Commands.VerifyApplicationDocument;
public sealed class VerifyApplicationDocumentCommandHandler
   : ISystemDocumentVerificationService, IRequestHandler<
       VerifyApplicationDocumentCommand,
       DocumentVerificationResult?>
{
   private readonly ITniApplicationRepository _applicationRepository;
   private readonly ITniApplicationDocumentRepository _documentRepository;
   private readonly ICurrentEmployeeService _currentEmployeeService;
   private readonly IUnitOfWork _unitOfWork;
   private readonly IDocumentVerificationService _verificationService;
   private readonly ILogger<VerifyApplicationDocumentCommandHandler> _logger;
   private const int MaxProcessingAttempts = 3;
   private const int RetryDelayMinutes = 5;
   public VerifyApplicationDocumentCommandHandler(
       ITniApplicationRepository applicationRepository,
       ITniApplicationDocumentRepository documentRepository,
       ICurrentEmployeeService currentEmployeeService,
       IUnitOfWork unitOfWork,
       IDocumentVerificationService verificationService,
       ILogger<VerifyApplicationDocumentCommandHandler> logger)
   {
       _applicationRepository = applicationRepository;
       _documentRepository = documentRepository;
       _currentEmployeeService = currentEmployeeService;
       _unitOfWork = unitOfWork;
       _verificationService = verificationService;
       _logger = logger;
   }
   public async Task<DocumentVerificationResult?> Handle(
       VerifyApplicationDocumentCommand request,
       CancellationToken cancellationToken)
   {
       var employee = await _currentEmployeeService.GetCurrentEmployeeAsync(cancellationToken);
       var application = await _applicationRepository.GetByIdAsync(request.ApplicationId, cancellationToken);
       if (application is null || application.EmployeeUserId != employee.UserId) return null;
       var document = await _documentRepository.GetByIdAsync(request.DocumentId, cancellationToken);
       if (document is null || document.ApplicationId != request.ApplicationId) return null;
       return await VerifyCoreAsync(application, document, "Employee", $"employee:{employee.UserId:N}", cancellationToken);
   }

   // Trusted internal entry point. No current-employee lookup or identity impersonation occurs.
   public async Task<DocumentVerificationResult?> VerifyAsSystemAsync(
       Guid applicationId, Guid documentId, string correlationId,
       CancellationToken cancellationToken = default)
   {
       if (applicationId == Guid.Empty || documentId == Guid.Empty)
           throw new ArgumentException("Valid application and document IDs are required.");
       if (string.IsNullOrWhiteSpace(correlationId))
           throw new ArgumentException("A correlation ID is required.", nameof(correlationId));
       var application = await _applicationRepository.GetByIdAsync(applicationId, cancellationToken);
       if (application is null) return null;
       var document = await _documentRepository.GetByIdAsync(documentId, cancellationToken);
       if (document is null || document.ApplicationId != applicationId) return null;
       return await VerifyCoreAsync(application, document, "System", correlationId, cancellationToken);
   }

   private async Task<DocumentVerificationResult> VerifyCoreAsync(
       TNI.Domain.Entities.TniApplication application,
       TNI.Domain.Entities.TniApplicationDocument document,
       string actorRole, string correlationId, CancellationToken cancellationToken)
   {
       _logger.LogInformation(
           "Starting document verification. ApplicationId={ApplicationId}, DocumentId={DocumentId}, EmployeeId={EmployeeId}, ActorRole={ActorRole}, CorrelationId={CorrelationId}",
           application.Id, document.Id, application.EmployeeId, actorRole, correlationId);
       document.StartProcessing();
       await _unitOfWork.SaveChangesAsync(cancellationToken);
       DocumentVerificationResult result;
       try
       {
           result = await _verificationService.VerifyAsync(document, cancellationToken);
       }
       catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
       {
           throw;
       }
       catch (Exception exception)
       {
           _logger.LogError(exception,
               "Document verification failed with a technical error. DocumentId={DocumentId}",
               document.Id);
           var retryAt = DateTime.UtcNow.AddMinutes(RetryDelayMinutes);
           document.MarkProcessingFailed(
               "A technical error occurred during document verification.", retryAt, MaxProcessingAttempts);
           await _unitOfWork.SaveChangesAsync(cancellationToken);
           return new DocumentVerificationResult(DocumentVerificationStatus.Failed,
               "Document verification encountered a technical error. Please try again later.");
       }

       switch (result.Status)
       {
           case DocumentVerificationStatus.Verified:
               document.MarkVerified(result.Notes);
               break;
           case DocumentVerificationStatus.Rejected:
               document.MarkRejected(result.Notes ?? "Document verification failed.");
               break;
           case DocumentVerificationStatus.RequiresReview:
               document.MarkRequiresReview(result.Notes ?? "Manual review is required.");
               break;
           case DocumentVerificationStatus.Failed:
               document.MarkProcessingFailed(result.Notes ?? "Verification failed.",
                   DateTime.UtcNow.AddMinutes(RetryDelayMinutes), MaxProcessingAttempts);
               break;
           default:
               throw new InvalidOperationException("The verification service returned an invalid final status.");
       }
       await _unitOfWork.SaveChangesAsync(cancellationToken);
       return result;
   }

}