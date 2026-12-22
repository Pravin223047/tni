using TNI.Domain.Entities;

namespace TNI.Application.Abstractions.Processing;

/// <summary>Stable keys for one application processing cycle.</summary>
public static class ApplicationProcessingJobKeys
{
    public static string ForApplicationState(TniApplication application)
    {
        ArgumentNullException.ThrowIfNull(application);
        return $"claim-processing:{application.Id:N}:{application.UpdatedAt.ToUniversalTime().Ticks}";
    }

    public static string ForRecovery(TniApplication application)
    {
        ArgumentNullException.ThrowIfNull(application);
        return $"claim-processing-recovery:{application.Id:N}:{application.UpdatedAt.ToUniversalTime().Ticks}";
    }
}
