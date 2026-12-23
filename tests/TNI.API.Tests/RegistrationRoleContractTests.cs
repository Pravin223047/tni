using TNI.Application.Features.Authentication.Commands.RegisterEmployee;

namespace TNI.API.Tests;

public sealed class RegistrationRoleContractTests
{
    [Fact]
    public void PublicRegistrationCommand_DoesNotAcceptRoleSelection()
    {
        var properties = typeof(RegisterEmployeeCommand).GetProperties();
        Assert.DoesNotContain(properties, property =>
            property.Name.Contains("Role", StringComparison.OrdinalIgnoreCase));
    }
}
