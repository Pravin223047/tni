using MediatR;

namespace TNI.Application.Features.Authentication.Commands.RegisterEmployee;

public sealed record RegisterEmployeeCommand(

    string EmployeeId,

    string FullName,

    string Email,

    string Password) : IRequest<Guid>
{
    public string? VerificationBaseUrl { get; init; }
}

public sealed class EmployeeAlreadyExistsException : Exception
{
    public EmployeeAlreadyExistsException()
        : base("An employee with this Employee ID already exists.")
    {
    }
}