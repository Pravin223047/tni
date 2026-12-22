using MediatR;
using TNI.Application.Abstractions.Identity;
using TNI.Application.Abstractions.Persistence;
using TNI.Application.Abstractions.Processing;

namespace TNI.Application.Features.ResubmitApplication.Commands;

public sealed class ResubmitApplicationCommandHandler : IRequestHandler<ResubmitApplicationCommand, bool>
{
    private readonly ITniApplicationRepository _applications;
    private readonly IApplicationProcessingEnqueuer _processingEnqueuer;
    private readonly ICurrentEmployeeService _currentEmployee;
    private readonly IUnitOfWork _unitOfWork;

    public ResubmitApplicationCommandHandler(ITniApplicationRepository applications,
        IApplicationProcessingEnqueuer processingEnqueuer,
        ICurrentEmployeeService currentEmployee, IUnitOfWork unitOfWork)
    {
        _applications = applications;
        _processingEnqueuer = processingEnqueuer;
        _currentEmployee = currentEmployee;
        _unitOfWork = unitOfWork;
    }

    public async Task<bool> Handle(ResubmitApplicationCommand request, CancellationToken cancellationToken)
    {
        var employee = await _currentEmployee.GetCurrentEmployeeAsync(cancellationToken);
        var application = await _applications.GetByIdAsync(request.ApplicationId, cancellationToken)
            ?? throw new KeyNotFoundException("Application not found.");
        if (application.EmployeeUserId != employee.UserId)
            throw new UnauthorizedAccessException("You are not authorized to resubmit this application.");

        application.Resubmit();
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        await _processingEnqueuer.EnqueueWhenReadyAsync(application, cancellationToken);

        return true;
    }
}
