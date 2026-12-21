namespace TNI.Domain.Enums;

public enum TniDocumentType
{
    SponsorshipApprovalLetter = 1,
    // Compatibility alias: persisted value 1 and older integrations remain valid.
    ScholarshipApprovalLetter = SponsorshipApprovalLetter,
    BankStatement = 2,
    ExamPaymentReceipt = 3,
    ExamCertificate = 4,
}
