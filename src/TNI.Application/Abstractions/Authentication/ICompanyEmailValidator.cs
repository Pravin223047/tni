namespace TNI.Application.Abstractions.Authentication;

public interface ICompanyEmailValidator
{
    bool IsValidCompanyEmail(string? email);
}