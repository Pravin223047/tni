using MediatR;

using TNI.Application.Abstractions.Authentication;

namespace TNI.Application.Features.Authentication.Commands.LoginEmployee;

public sealed class LoginEmployeeCommandHandler

    : IRequestHandler<LoginEmployeeCommand, LoginEmployeeResponse>

{

    private readonly IEmployeeLoginService _loginService;

    private readonly IJwtTokenService _jwtTokenService;

    public LoginEmployeeCommandHandler(

        IEmployeeLoginService loginService,

        IJwtTokenService jwtTokenService)

    {

        _loginService = loginService;

        _jwtTokenService = jwtTokenService;

    }

    public async Task<LoginEmployeeResponse> Handle(

        LoginEmployeeCommand request,

        CancellationToken cancellationToken)

    {

        var employee = await _loginService.AuthenticateAsync(

            request.Email,

            request.Password,

            cancellationToken);

        if (employee is null)

        {

            throw new UnauthorizedAccessException(

                "Invalid credentials or account is not verified.");

        }

        var token = await _jwtTokenService.GenerateTokenAsync(employee);

        return new LoginEmployeeResponse(

            AccessToken: token,

            TokenType: "Bearer",

            UserId: employee.UserId,

            EmployeeId: employee.EmployeeId,

            FullName: employee.FullName,

            Email: employee.Email,

            Roles: employee.Roles);

    }

}
 