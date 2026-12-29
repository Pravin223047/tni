using System.Security.Claims;

using Microsoft.AspNetCore.Http;

using TNI.Application.Abstractions.Identity;

namespace TNI.Infrastructure.Identity;

public sealed class CurrentEmployeeService : ICurrentEmployeeService

{

    private readonly IHttpContextAccessor _httpContextAccessor;

    public CurrentEmployeeService(

        IHttpContextAccessor httpContextAccessor)

    {

        _httpContextAccessor = httpContextAccessor;

    }

    public Task<CurrentEmployee> GetCurrentEmployeeAsync(

        CancellationToken cancellationToken = default)

    {

        var user = _httpContextAccessor.HttpContext?.User;

        if (user?.Identity?.IsAuthenticated != true)

        {

            throw new UnauthorizedAccessException(

                "Authenticated employee information is unavailable.");

        }

        var userIdValue = user.FindFirstValue(

            ClaimTypes.NameIdentifier);

        var employeeId = user.FindFirstValue("employeeId");

        if (!Guid.TryParse(userIdValue, out var userId))

        {

            throw new UnauthorizedAccessException(

                "Invalid authenticated employee identity.");

        }

        if (string.IsNullOrWhiteSpace(employeeId))

        {

            throw new UnauthorizedAccessException(

                "Employee ID claim is missing.");

        }

        var employee = new CurrentEmployee(

            userId,

            employeeId);

        return Task.FromResult(employee);

    }

}
 