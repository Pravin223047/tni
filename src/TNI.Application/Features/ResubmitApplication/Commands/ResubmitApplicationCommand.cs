using MediatR;

namespace TNI.Application.Features.ResubmitApplication.Commands;

public sealed record ResubmitApplicationCommand(Guid ApplicationId) : IRequest<bool>;
