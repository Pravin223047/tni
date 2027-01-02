namespace TNI.Domain.Entities;

/// <summary>Singleton Admin-uploaded signature. It is deliberately not a
/// general branding asset: application services expose it only to the
/// sponsorship letter and claim-approval PDF generators.</summary>
public sealed class TniApprovalSignature
{
    public int Id { get; private set; } = 1;
    public byte[] ImageBytes { get; private set; } = [];
    public string ContentType { get; private set; } = "";
    public string FileName { get; private set; } = "";
    public string Sha256 { get; private set; } = "";
    public string UploadedByEmail { get; private set; } = "";
    public DateTime UploadedAtUtc { get; private set; }
    private TniApprovalSignature() { }
    public static TniApprovalSignature Create(byte[] bytes,string contentType,string fileName,string sha256,string uploadedBy)
    { var x=new TniApprovalSignature(); x.Update(bytes,contentType,fileName,sha256,uploadedBy); return x; }
    public void Update(byte[] bytes,string contentType,string fileName,string sha256,string uploadedBy)
    { Id=1; ImageBytes=bytes; ContentType=contentType; FileName=fileName; Sha256=sha256; UploadedByEmail=uploadedBy; UploadedAtUtc=DateTime.UtcNow; }
}
