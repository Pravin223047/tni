using MediatR;
using TNI.Application.Abstractions.Identity;
using TNI.Application.Abstractions.Persistence;
using TNI.Application.Abstractions.Verification;
using TNI.Domain.Enums;
namespace TNI.Application.Features.DocumentVerification.Commands.VerifyApplicationDocument;
public sealed class VerifyApplicationDocumentCommandHandler
   : IRequestHandler<
       VerifyApplicationDocumentCommand,
       DocumentVerificationResult?>
{
   private readonly ITniApplicationRepository _applicationRepository;
   private readonly ITniApplicationDocumentRepository _documentRepository;
   private readonly ICurrentEmployeeService _currentEmployeeService;
   private readonly IUnitOfWork _unitOfWork;
   private readonly IDocumentVerificationService _verificationService;
   private const int MaxProcessingAttempts = 3;
   private const int RetryDelayMinutes = 5;
   public VerifyApplicationDocumentCommandHandler(
       ITniApplicationRepository applicationRepository,
       ITniApplicationDocumentRepository documentRepository,
       ICurrentEmployeeService currentEmployeeService,
       IUnitOfWork unitOfWork,
       IDocumentVerificationService verificationService)
   {
       _applicationRepository = applicationRepository;
       _documentRepository = documentRepository;
       _currentEmployeeService = currentEmployeeService;
       _unitOfWork = unitOfWork;
       _verificationService = verificationService;
   }
   public async Task<DocumentVerificationResult?> Handle(
       VerifyApplicationDocumentCommand request,
       CancellationToken cancellationToken)
   {
       var currentEmployee =
           await _currentEmployeeService.GetCurrentEmployeeAsync(
               cancellationToken);
       var application = await _applicationRepository.GetByIdAsync(
           request.ApplicationId,
           cancellationToken);
       if (application is null ||
           application.EmployeeUserId != currentEmployee.UserId)
       {
           return null;
       }
       var document = await _documentRepository.GetByIdAsync(
           request.DocumentId,
           cancellationToken);
       if (document is null ||
           document.ApplicationId != request.ApplicationId)
       {
           return null;
       }
       // Move the document into processing.
       document.StartProcessing();
       await _unitOfWork.SaveChangesAsync(cancellationToken);
       DocumentVerificationResult result;
       try
       {
           // Perform document verification.
           result = await _verificationService.VerifyAsync(
               document,
               cancellationToken);
       }
       catch (OperationCanceledException)
           when (cancellationToken.IsCancellationRequested)
       {
           // Do not classify request cancellation as a technical failure.
           throw;
       }
       catch (Exception)
       {
           // Record a technical processing failure.
           var retryAt = DateTime.UtcNow.AddMinutes(
               RetryDelayMinutes);
           document.MarkProcessingFailed(
               "A technical error occurred during document verification.",
               retryAt,
               MaxProcessingAttempts);
           await _unitOfWork.SaveChangesAsync(cancellationToken);
           return new DocumentVerificationResult(
               DocumentVerificationStatus.Failed,
               "Document verification encountered a technical error. " +
               "Please try again later.");
       }
       // Apply the verification result.
       switch (result.Status)
       {
           case DocumentVerificationStatus.Verified:
               document.MarkVerified(result.Notes);
               break;
           case DocumentVerificationStatus.Rejected:
               document.MarkRejected(
                   result.Notes ?? "Document verification failed.");
               break;
           case DocumentVerificationStatus.RequiresReview:
               document.MarkRequiresReview(
                   result.Notes ?? "Manual review is required.");
               break;
           default:
               throw new InvalidOperationException(
                   "The verification service returned an invalid final status.");
       }
       await _unitOfWork.SaveChangesAsync(cancellationToken);
       return result;
   }
}