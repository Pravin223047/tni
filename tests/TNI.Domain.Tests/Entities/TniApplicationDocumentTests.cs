using TNI.Domain.Entities;

using TNI.Domain.Enums;

using Xunit;

namespace TNI.Domain.Tests.Entities;

public class TniApplicationDocumentTests

{

    private static readonly Guid ApplicationId = Guid.NewGuid();

    private static readonly Guid EmployeeUserId = Guid.NewGuid();

    private static readonly string ValidSha256Hash = new('A', 64);

    private static TniApplicationDocument CreateValidDocument()

    {

        return TniApplicationDocument.Create(

            applicationId: ApplicationId,

            uploadedByUserId: EmployeeUserId,

            documentType: TniDocumentType.BankStatement,

            originalFileName: "bank-statement.pdf",

            storageKey: "applications/2026/document-001",

            sha256Hash: ValidSha256Hash,

            contentType: "application/pdf",

            fileSizeBytes: 1024 * 1024

        );

    }

    // =========================================

    // Document Creation Tests

    // =========================================

    [Fact]

    public void Create_WithValidData_ShouldCreateDocument()

    {

        var document = CreateValidDocument();

        Assert.NotEqual(Guid.Empty, document.Id);

        Assert.Equal(ApplicationId, document.ApplicationId);

        Assert.Equal(EmployeeUserId, document.UploadedByUserId);

        Assert.Equal(TniDocumentType.BankStatement, document.DocumentType);

        Assert.Equal("bank-statement.pdf", document.OriginalFileName);

        Assert.Equal("applications/2026/document-001", document.StorageKey);

        Assert.Equal("application/pdf", document.ContentType);

        Assert.Equal(1024 * 1024, document.FileSizeBytes);

        Assert.Equal(

            DocumentVerificationStatus.Pending,

            document.VerificationStatus);

    }

    [Fact]

    public void Create_WithEmptyApplicationId_ShouldThrowException()

    {

        Assert.Throws<ArgumentException>(() =>

            TniApplicationDocument.Create(

                Guid.Empty,

                EmployeeUserId,

                TniDocumentType.BankStatement,

                "bank-statement.pdf",

                "applications/document-001",

                ValidSha256Hash,

                "application/pdf",

                1024

            ));

    }

    [Fact]

    public void Create_WithEmptyUploaderId_ShouldThrowException()

    {

        Assert.Throws<ArgumentException>(() =>

            TniApplicationDocument.Create(

                ApplicationId,

                Guid.Empty,

                TniDocumentType.BankStatement,

                "bank-statement.pdf",

                "applications/document-001",

                ValidSha256Hash,

                "application/pdf",

                1024

            ));

    }

    [Fact]

    public void Create_WithInvalidDocumentType_ShouldThrowException()

    {

        Assert.Throws<ArgumentOutOfRangeException>(() =>

            TniApplicationDocument.Create(

                ApplicationId,

                EmployeeUserId,

                (TniDocumentType)999,

                "document.pdf",

                "applications/document-001",

                ValidSha256Hash,

                "application/pdf",

                1024

            ));

    }

    // =========================================

    // Filename and Storage Validation Tests

    // =========================================

    [Fact]

    public void Create_WithEmptyFileName_ShouldThrowException()

    {

        Assert.Throws<ArgumentException>(() =>

            TniApplicationDocument.Create(

                ApplicationId,

                EmployeeUserId,

                TniDocumentType.BankStatement,

                "",

                "applications/document-001",

                ValidSha256Hash,

                "application/pdf",

                1024

            ));

    }

    [Fact]

    public void Create_WithFileNameExceeding255Characters_ShouldThrowException()

    {

        var fileName = new string('a', 256) + ".pdf";

        Assert.Throws<ArgumentException>(() =>

            TniApplicationDocument.Create(

                ApplicationId,

                EmployeeUserId,

                TniDocumentType.BankStatement,

                fileName,

                "applications/document-001",

                ValidSha256Hash,

                "application/pdf",

                1024

            ));

    }

    [Fact]

    public void Create_WithEmptyStorageKey_ShouldThrowException()

    {

        Assert.Throws<ArgumentException>(() =>

            TniApplicationDocument.Create(

                ApplicationId,

                EmployeeUserId,

                TniDocumentType.BankStatement,

                "bank-statement.pdf",

                "",

                ValidSha256Hash,

                "application/pdf",

                1024

            ));

    }

    [Fact]

    public void Create_WithStorageKeyExceeding500Characters_ShouldThrowException()

    {

        var storageKey = new string('a', 501);

        Assert.Throws<ArgumentException>(() =>

            TniApplicationDocument.Create(

                ApplicationId,

                EmployeeUserId,

                TniDocumentType.BankStatement,

                "bank-statement.pdf",

                storageKey,

                ValidSha256Hash,

                "application/pdf",

                1024

            ));

    }

    [Fact]

    public void Create_WithEmptyContentType_ShouldThrowException()

    {

        Assert.Throws<ArgumentException>(() =>

            TniApplicationDocument.Create(

                ApplicationId,

                EmployeeUserId,

                TniDocumentType.BankStatement,

                "bank-statement.pdf",

                "applications/document-001",

                ValidSha256Hash,

                "",

                1024

            ));

    }

    [Fact]

    public void Create_WithContentTypeExceeding150Characters_ShouldThrowException()

    {

        var contentType = new string('a', 151);

        Assert.Throws<ArgumentException>(() =>

            TniApplicationDocument.Create(

                ApplicationId,

                EmployeeUserId,

                TniDocumentType.BankStatement,

                "bank-statement.pdf",

                "applications/document-001",

                ValidSha256Hash,

                contentType,

                1024

            ));

    }

    // =========================================

    // File Size Validation Tests

    // =========================================

    [Fact]

    public void Create_WithZeroFileSize_ShouldThrowException()

    {

        Assert.Throws<ArgumentOutOfRangeException>(() =>

            TniApplicationDocument.Create(

                ApplicationId,

                EmployeeUserId,

                TniDocumentType.BankStatement,

                "bank-statement.pdf",

                "applications/document-001",

                ValidSha256Hash,

                "application/pdf",

                0

            ));

    }

    [Fact]

    public void Create_WithNegativeFileSize_ShouldThrowException()

    {

        Assert.Throws<ArgumentOutOfRangeException>(() =>

            TniApplicationDocument.Create(

                ApplicationId,

                EmployeeUserId,

                TniDocumentType.BankStatement,

                "bank-statement.pdf",

                "applications/document-001",

                ValidSha256Hash,

                "application/pdf",

                -100

            ));

    }

    [Fact]

    public void Create_WithFileSizeAbove10MB_ShouldThrowException()

    {

        var fileSize = TniApplicationDocument.MaxFileSizeBytes + 1;

        Assert.Throws<ArgumentOutOfRangeException>(() =>

            TniApplicationDocument.Create(

                ApplicationId,

                EmployeeUserId,

                TniDocumentType.BankStatement,

                "bank-statement.pdf",

                "applications/document-001",

                ValidSha256Hash,

                "application/pdf",

                fileSize

            ));

    }

    [Fact]

    public void Create_WithExactly10MB_ShouldSucceed()

    {

        var document = TniApplicationDocument.Create(

            ApplicationId,

            EmployeeUserId,

            TniDocumentType.BankStatement,

            "bank-statement.pdf",

            "applications/document-001",

            ValidSha256Hash,

            "application/pdf",

            TniApplicationDocument.MaxFileSizeBytes

        );

        Assert.Equal(

            TniApplicationDocument.MaxFileSizeBytes,

            document.FileSizeBytes);

    }

    // =========================================

    // Document Processing Tests

    // =========================================

    [Fact]

    public void StartProcessing_WhenPending_ShouldMoveToProcessing()

    {

        var document = CreateValidDocument();

        document.StartProcessing();

        Assert.Equal(

            DocumentVerificationStatus.Processing,

            document.VerificationStatus);

    }

    [Fact]

    public void StartProcessing_WhenAlreadyProcessing_ShouldThrowException()

    {

        var document = CreateValidDocument();

        document.StartProcessing();

        Assert.Throws<InvalidOperationException>(() =>

            document.StartProcessing());

    }

    // =========================================

    // Document Verification Tests

    // =========================================

    [Fact]

    public void MarkVerified_WhenProcessing_ShouldMarkDocumentVerified()

    {

        var document = CreateValidDocument();

        document.StartProcessing();

        document.MarkVerified("Document details successfully verified.");

        Assert.Equal(

            DocumentVerificationStatus.Verified,

            document.VerificationStatus);

        Assert.Equal(

            "Document details successfully verified.",

            document.VerificationNotes);

        Assert.NotNull(document.VerifiedAt);

    }

    [Fact]

    public void MarkVerified_WhenNotProcessing_ShouldThrowException()

    {

        var document = CreateValidDocument();

        Assert.Throws<InvalidOperationException>(() =>

            document.MarkVerified("Verified."));

    }

    [Fact]

    public void MarkRejected_WhenProcessing_ShouldRejectDocument()

    {

        var document = CreateValidDocument();

        document.StartProcessing();

        document.MarkRejected("Document information does not match.");

        Assert.Equal(

            DocumentVerificationStatus.Rejected,

            document.VerificationStatus);

        Assert.Equal(

            "Document information does not match.",

            document.VerificationNotes);

        Assert.NotNull(document.VerifiedAt);

    }

    [Fact]

    public void MarkRejected_WithEmptyReason_ShouldThrowException()

    {

        var document = CreateValidDocument();

        document.StartProcessing();

        Assert.Throws<ArgumentException>(() =>

            document.MarkRejected(" "));

    }

    [Fact]

    public void MarkRejected_WhenNotProcessing_ShouldThrowException()

    {

        var document = CreateValidDocument();

        Assert.Throws<InvalidOperationException>(() =>

            document.MarkRejected("Invalid document."));

    }

    [Fact]

    public void MarkRequiresReview_WhenProcessing_ShouldUpdateStatus()

    {

        var document = CreateValidDocument();

        document.StartProcessing();

        document.MarkRequiresReview(

            "Document requires manual verification.");

        Assert.Equal(

            DocumentVerificationStatus.RequiresReview,

            document.VerificationStatus);

        Assert.Equal(

            "Document requires manual verification.",

            document.VerificationNotes);

    }

    [Fact]

    public void MarkRequiresReview_WithEmptyReason_ShouldThrowException()

    {

        var document = CreateValidDocument();

        document.StartProcessing();

        Assert.Throws<ArgumentException>(() =>

            document.MarkRequiresReview(" "));

    }

    [Fact]

    public void MarkRequiresReview_WhenNotProcessing_ShouldThrowException()

    {

        var document = CreateValidDocument();

        Assert.Throws<InvalidOperationException>(() =>

            document.MarkRequiresReview("Manual review required."));

    }

    [Fact]
    public void ResolveManualReview_WhenRequiresReviewAndVerified_ShouldMarkVerified()
    {
        var document = CreateValidDocument();
        document.StartProcessing();
        document.MarkRequiresReview("HR review required.");

        document.ResolveManualReview(true, "Receipt matches the submitted claim.");

        Assert.Equal(DocumentVerificationStatus.Verified, document.VerificationStatus);
        Assert.Equal("Receipt matches the submitted claim.", document.VerificationNotes);
        Assert.NotNull(document.VerifiedAt);
    }

    [Fact]
    public void ResolveManualReview_WhenRequiresReviewAndRejected_ShouldMarkRejected()
    {
        var document = CreateValidDocument();
        document.StartProcessing();
        document.MarkRequiresReview("HR review required.");

        document.ResolveManualReview(false, "Receipt does not match the claim.");

        Assert.Equal(DocumentVerificationStatus.Rejected, document.VerificationStatus);
        Assert.Equal("Receipt does not match the claim.", document.VerificationNotes);
    }

    [Fact]
    public void ResolveManualReview_WhenNotRequiresReview_ShouldThrow()
    {
        var document = CreateValidDocument();

        Assert.Throws<InvalidOperationException>(() =>
            document.ResolveManualReview(true, "Checked by HR."));
    }

}