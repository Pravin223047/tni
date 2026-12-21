namespace TNI.API.Contracts.Authentication;

public sealed record CurrentUserResponse(
    bool IsAuthenticated,
    Guid UserId,
    string? EmployeeId,
    string? FullName,
    string? Email);
