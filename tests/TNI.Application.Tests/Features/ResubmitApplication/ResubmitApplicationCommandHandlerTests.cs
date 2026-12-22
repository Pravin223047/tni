using Moq;
using TNI.Application.Abstractions.Identity;
using TNI.Application.Abstractions.Persistence;
using TNI.Application.Abstractions.Processing;
using TNI.Application.Features.ResubmitApplication.Commands;
using TNI.Domain.Entities;

namespace TNI.Application.Tests.Features.ResubmitApplication;

public sealed class ResubmitApplicationCommandHandlerTests
{
    [Fact]
    public async Task Handle_OwnedInformationRequestedClaimResubmitsAndEnsuresProcessingEnqueue()
    {
        var employeeId = Guid.NewGuid();
        var application = TniApplication.Create(employeeId, "EMP-B2", "TNI-B2-RESUBMIT", "AZ-204", "Microsoft", "AZ-204", "Cloud",
            new DateTime(2026, 12, 1), "Passed", 1000m, "SP-1", new DateTime(2026, 11, 1), null, 1000m, 0m, 0m, 1000m, null);
        application.StartReview();
        application.RequestInformation(Guid.NewGuid(), "Please provide the missing receipt.");
        var applications = new Mock<ITniApplicationRepository>();
        applications.Setup(x => x.GetByIdAsync(application.Id, It.IsAny<CancellationToken>())).ReturnsAsync(application);
        var currentEmployee = new Mock<ICurrentEmployeeService>();
        currentEmployee.Setup(x => x.GetCurrentEmployeeAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CurrentEmployee(employeeId, "EMP-B2"));
        var unitOfWork = new Mock<IUnitOfWork>();
        unitOfWork.Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);
        var enqueuer = new Mock<IApplicationProcessingEnqueuer>();
        enqueuer.Setup(x => x.EnqueueWhenReadyAsync(application, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        var handler = new ResubmitApplicationCommandHandler(applications.Object, enqueuer.Object, currentEmployee.Object, unitOfWork.Object);

        var result = await handler.Handle(new ResubmitApplicationCommand(application.Id), CancellationToken.None);

        Assert.True(result);
        Assert.Equal(TNI.Domain.Enums.TniApplicationStatus.Submitted, application.Status);
        unitOfWork.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        enqueuer.Verify(x => x.EnqueueWhenReadyAsync(application, It.IsAny<CancellationToken>()), Times.Once);
    }
}
