namespace TNI.Application.Abstractions.Identity;

public interface ICurrentEmployeeService
{
   Task<CurrentEmployee> GetCurrentEmployeeAsync(CancellationToken cancellationToken = default);
}

public sealed record CurrentEmployee(Guid UserId, string EmployeeId, bool IsExactAdmin = false);