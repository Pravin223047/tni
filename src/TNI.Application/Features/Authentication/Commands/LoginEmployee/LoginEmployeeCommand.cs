using MediatR;

namespace TNI.Application.Features.Authentication.Commands.LoginEmployee;

public sealed record LoginEmployeeCommand(

    string Email,

    string Password

) : IRequest<LoginEmployeeResponse>;

public sealed record LoginEmployeeResponse(

    string AccessToken,

    string TokenType,

    Guid UserId,

    string EmployeeId,

    string FullName,

    string Email,

    IReadOnlyList<string> Roles

);
 