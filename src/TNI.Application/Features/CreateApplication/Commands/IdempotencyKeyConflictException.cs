namespace TNI.Application.Features.CreateApplication.Commands;

public sealed class IdempotencyKeyConflictException : Exception
{
    public IdempotencyKeyConflictException() : base("The submission key was already used with different application details.") { }
}
