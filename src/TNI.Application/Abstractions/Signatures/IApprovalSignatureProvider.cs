namespace TNI.Application.Abstractions.Signatures;

/// <summary>Returns the Admin-uploaded approval signature. Callers are
/// restricted by design to sponsorship-letter and claim-approval PDF
/// generation; it is never exposed as a public/branding asset.</summary>
public interface IApprovalSignatureProvider
{
    Task<byte[]?> GetApprovalSignatureAsync(CancellationToken cancellationToken = default);
}
