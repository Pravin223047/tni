namespace TNI.Application.Features.Training;

public sealed record SponsorshipParticipant(
    string Name, string EmployeeId, string CertificationName,
    string CurrentSkill, decimal CostPerParticipant, bool IsCostIncluded);

/// <summary>Complete data printed on the generated sponsorship letter.</summary>
public sealed record SponsorshipLetterData(
    string SponsorshipReference,
    string ApplicationNumber,
    string EmployeeName,
    string EmployeeId,
    string EmployeeEmail,
    string Designation,
    string Location,
    string HrEmail,
    string Sponsorship,
    string Mode,
    int PriorityDays,
    string CertificationType,
    string CertificationName,
    string Subtopic,
    string Objective,
    string NeedForTraining,
    string BusinessJustification,
    string BusinessPoc,
    string AreaOfImprovement,
    string CurrentProficiency,
    string ExpectedProficiency,
    decimal Cost,
    decimal CostOfCertification,
    decimal TotalEstimatedCost,
    string? HrRemarks,
    string ApprovedBy,
    DateTime ApprovedAtUtc,
    DateTime GeneratedAtUtc,
    DateTime ExpiresAtUtc,
    bool IsCancelled,
    byte[]? SignatureBytes,
    IReadOnlyList<SponsorshipParticipant> Participants);

public interface ISponsorshipLetterPdfGenerator
{
    byte[] Generate(SponsorshipLetterData data);
}
