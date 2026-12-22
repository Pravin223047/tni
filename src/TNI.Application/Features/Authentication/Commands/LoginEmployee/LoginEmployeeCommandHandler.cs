using MediatR;
using TNI.Application.Abstractions.Authentication;

namespace TNI.Application.Features.Authentication.Commands.LoginEmployee;

public sealed class LoginEmployeeCommandHandler : IRequestHandler<LoginEmployeeCommand, LoginEmployeeResponse>
{
    private readonly IEmployeeLoginService _loginService;
    private readonly IJwtTokenService _jwtTokenService;

    public LoginEmployeeCommandHandler(IEmployeeLoginService loginService, IJwtTokenService jwtTokenService)
    {
        _loginService = loginService;
        _jwtTokenService = jwtTokenService;
    }

    public async Task<LoginEmployeeResponse> Handle(LoginEmployeeCommand request, CancellationToken cancellationToken)
    {
        var result = await _loginService.AuthenticateAsync(request.Email, request.Password, cancellationToken);
        if (result.Status == EmployeeLoginStatus.EmailUnconfirmed)
            throw new EmailUnconfirmedException();

        if (result.Status != EmployeeLoginStatus.Succeeded || result.Employee is null)
            throw new UnauthorizedAccessException("Invalid credentials or account is not verified.");

        var employee = result.Employee;
        var token = await _jwtTokenService.GenerateTokenAsync(employee);
        return new LoginEmployeeResponse(token, "Bearer", employee.UserId, employee.EmployeeId, employee.FullName, employee.Email, employee.Roles);
    }
}

public sealed class EmailUnconfirmedException : UnauthorizedAccessException
{
    public EmailUnconfirmedException() : base("Invalid credentials or account is not verified.") { }
}
