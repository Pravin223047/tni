using FluentValidation;

namespace TNI.Application.Features.Authentication.Commands.LoginEmployee;

public sealed class LoginEmployeeCommandValidator

    : AbstractValidator<LoginEmployeeCommand>

{

    public LoginEmployeeCommandValidator()

    {

        RuleFor(x => x.Email)

            .NotEmpty()

            .EmailAddress();

        RuleFor(x => x.Password)

            .NotEmpty();

    }

}
 