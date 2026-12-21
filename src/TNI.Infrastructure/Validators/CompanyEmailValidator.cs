using TNI.Application.Abstractions.Authentication;

namespace TNI.Infrastructure.Validators;

public sealed class CompanyEmailValidator : ICompanyEmailValidator

{

    private const string AllowedDomain = "yash.com";

    public bool IsValidCompanyEmail(string? email)

    {

        if (string.IsNullOrWhiteSpace(email))

            return false;

        var parts = email.Trim().Split('@');

        if (parts.Length != 2)

            return false;

        if (string.IsNullOrWhiteSpace(parts[0]))

            return false;

        return string.Equals(

            parts[1],

            AllowedDomain,

            StringComparison.OrdinalIgnoreCase);

    }

}
 