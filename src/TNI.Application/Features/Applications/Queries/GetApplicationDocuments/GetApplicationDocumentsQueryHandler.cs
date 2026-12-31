using MediatR;
using TNI.Application.Abstractions.Identity;
using TNI.Application.Abstractions.Persistence;
using TNI.Application.Features.Applications.Queries.Shared;
namespace TNI.Application.Features.Applications.Queries.GetApplicationDocuments;
public sealed class GetApplicationDocumentsQueryHandler
   : IRequestHandler<
       GetApplicationDocumentsQuery,
       IReadOnlyList<ApplicationDocumentItem>?>
{
   private readonly ITniApplicationRepository _applicationRepository;
   private readonly ITniApplicationDocumentRepository _documentRepository;
   private readonly ICurrentEmployeeService _currentEmployeeService;
   public GetApplicationDocumentsQueryHandler(
       ITniApplicationRepository applicationRepository,
       ITniApplicationDocumentRepository documentRepository,
       ICurrentEmployeeService currentEmployeeService)
   {
       _applicationRepository = applicationRepository;
       _documentRepository = documentRepository;
       _currentEmployeeService = currentEmployeeService;
   }
   public async Task<IReadOnlyList<ApplicationDocumentItem>?> Handle(
       GetApplicationDocumentsQuery request,
       CancellationToken cancellationToken)
   {
       var currentEmployee =
           await _currentEmployeeService.GetCurrentEmployeeAsync(
               cancellationToken);
       var application = await _applicationRepository.GetForEmployeeDetailsAsync(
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
       return ApplicationDocumentSelection.SelectVisible(documents)
           .Select(document => new ApplicationDocumentItem(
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
               false,
               document.IsReplacementUnlocked,
               document.ReplacementUnlockReason
           ))
           .ToList();
   }
}