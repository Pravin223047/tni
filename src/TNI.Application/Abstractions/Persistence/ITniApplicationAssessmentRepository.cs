using TNI.Domain.Entities;

namespace TNI.Application.Abstractions.Persistence;

public interface ITniApplicationAssessmentRepository

{

    Task<TniApplicationAssessment?> AddOrGetExistingAsync(

        TniApplicationAssessment assessment,

        CancellationToken cancellationToken = default);

    Task<TniApplicationAssessment?> GetByFingerprintAsync(

        Guid applicationId,

        string evidenceFingerprint,

        string policyVersion,

        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<TniApplicationAssessment>> GetHistoryAsync(

        Guid applicationId,

        CancellationToken cancellationToken = default);

    Task<TniApplicationAssessment?> GetByIdAsync(

        Guid assessmentId,

        CancellationToken cancellationToken = default);

}
