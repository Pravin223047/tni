namespace TNI.Domain.Entities;
/// <summary>
/// Immutable record of an application assessment and the exact
/// normalized document extractions used to produce it.
/// </summary>
public sealed class TniApplicationAssessment
{
    public Guid Id { get; private set; }
    public Guid ApplicationId { get; private set; }
    public string AssessmentJson { get; private set; } = "{}";
    public string ExtractionReferencesJson { get; private set; } = "[]";
    public string EvidenceFingerprint { get; private set; } = string.Empty;
    public string PolicyVersion { get; private set; } = string.Empty;
    public DateTime AssessedAt { get; private set; }
    private TniApplicationAssessment()
    {
    }

    public static TniApplicationAssessment Create(
        Guid applicationId,
        string assessmentJson,
        string extractionReferencesJson,
        string evidenceFingerprint,
        string policyVersion)
    {
        if (applicationId == Guid.Empty)
            throw new ArgumentException(
                "A valid application ID is required.",
                nameof(applicationId));
        if (string.IsNullOrWhiteSpace(assessmentJson))
            throw new ArgumentException(
                "Assessment JSON is required.",
                nameof(assessmentJson));
        if (string.IsNullOrWhiteSpace(extractionReferencesJson))
            throw new ArgumentException(
                "Extraction references are required.",
                nameof(extractionReferencesJson));
        if (string.IsNullOrWhiteSpace(evidenceFingerprint))
            throw new ArgumentException(
                "Evidence fingerprint is required.",
                nameof(evidenceFingerprint));
        if (string.IsNullOrWhiteSpace(policyVersion))
            throw new ArgumentException(
                "Policy version is required.",
                nameof(policyVersion));
        return new TniApplicationAssessment
        {
            Id = Guid.NewGuid(),
            ApplicationId = applicationId,
            AssessmentJson = assessmentJson,
            ExtractionReferencesJson = extractionReferencesJson,
            EvidenceFingerprint = evidenceFingerprint,
            PolicyVersion = policyVersion,
            AssessedAt = DateTime.UtcNow
        };
    }
}
