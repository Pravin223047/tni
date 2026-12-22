namespace TNI.Domain.Enums;

/// <summary>Controls whether an employee may correct and resubmit a rejected claim.</summary>
public enum ClaimRejectionDisposition
{
    Resubmittable = 1,
    Closed = 2
}
