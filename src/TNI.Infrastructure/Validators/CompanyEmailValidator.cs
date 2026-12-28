using TNI.Application.Abstractions.Authentication;

namespace TNI.Infrastructure.Validators;

public sealed class CompanyEmailValidator : ICompanyEmailValidator

{

    // Temporary test allowance: remove mailinator.com before production launch.
    private static readonly string[] AllowedDomains = ["yash.com", "mailinator.com"];

    public bool IsValidCompanyEmail(string? email)

    {

        if (string.IsNullOrWhiteSpace(email))

            return false;

        var parts = email.Trim().Split('@');

        if (parts.Length != 2)

            return false;

        if (string.IsNullOrWhiteSpace(parts[0]))

            return false;

        return AllowedDomains.Contains(parts[1], StringComparer.OrdinalIgnoreCase);

    }

}
 