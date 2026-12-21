using MediatR;
using TNI.Application.Abstractions.Persistence;
using TNI.Domain.Entities;
using TNI.Application.Abstractions.Identity;

namespace TNI.Application.Features.CreateApplication.Commands;

public sealed class CreateApplicationCommandHandler
    : IRequestHandler<CreateApplicationCommand, Guid>
{
    private readonly ITniApplicationRepository _repository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentEmployeeService _currentEmployeeService;
    public CreateApplicationCommandHandler(
        ITniApplicationRepository repository,
        IUnitOfWork unitOfWork,
        ICurrentEmployeeService currentEmployeeService)
    {
        _repository = repository;
        _unitOfWork = unitOfWork;
        _currentEmployeeService = currentEmployeeService;
    }

    public async Task<Guid> Handle(
        CreateApplicationCommand request,
        CancellationToken cancellationToken)
    {
        var employee = await _currentEmployeeService.GetCurrentEmployeeAsync(
            cancellationToken);
        var applicationNumber = $"TNI-{DateTime.UtcNow:yyyyMMdd}-{Guid.NewGuid():N}"
            .ToUpperInvariant();
        var application = TniApplication.Create(
            employee.UserId,
            employee.EmployeeId,
            applicationNumber,
            request.CertificationName,
            request.Provider,
            request.ExamCode,
            request.Category,
            request.ExamDate.ToDateTime(TimeOnly.MinValue),
            request.Result,
            request.ApprovedAmount,
            request.ApprovalReference,
            request.ApprovalDate.ToDateTime(TimeOnly.MinValue),
            request.SponsorshipNotes,
            request.OriginalExamFee,
            request.DiscountAmount,
            request.TaxAmount,
            request.ActualAmountPaid,
            request.PaymentNotes);
        await _repository.AddAsync(application, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return application.Id;
    }
}
 