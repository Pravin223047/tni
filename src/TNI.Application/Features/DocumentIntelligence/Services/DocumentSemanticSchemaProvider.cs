using TNI.Application.Abstractions.Documents;

using TNI.Domain.Enums;

namespace TNI.Application.Features.DocumentIntelligence.Services;

public sealed class DocumentSemanticSchemaProvider : IDocumentSemanticSchemaProvider

{

    private static readonly IReadOnlyDictionary<TniDocumentType, DocumentSemanticSchema> Schemas =

        new Dictionary<TniDocumentType, DocumentSemanticSchema>

        {

            [TniDocumentType.SponsorshipApprovalLetter] = new DocumentSemanticSchema

            {

                DocumentType = nameof(TniDocumentType.SponsorshipApprovalLetter),

                Description = "Company sponsorship approval letter for a certification exam. Historical documents may use the legacy term scholarship.",

                ExtractionInstructions =

                    "Identify employee details, sponsored certification, approved amount, dates, sponsoring company and terms. " +

                    "Preserve exact amount expressions, including '+ Taxes'. Do not invent approval references.",

                Fields =

                [

                    Field("EmployeeId", "Employee identification number", "string", true),

                    Field("EmployeeName", "Employee name", "string", true),

                    Field("CertificationName", "Sponsored certification name", "string", true),

                    Field("Provider", "Certification provider", "string"),

                    Field("ExamCode", "Explicit exam code", "string"),

                    Field("ApprovalReference", "Explicit approval reference", "string"),

                    Field("ApprovedAmountText", "Original approved amount expression", "string"),

                    Field("ApprovedAmount", "Explicit numeric approved amount", "decimal"),

                    Field("Currency", "Currency", "string"),

                    Field("IssueDate", "Letter issue date", "date"),

                    Field("ApprovalDate", "Approval date", "date"),

                    Field("ExpiryDate", "Expiry date", "date"),

                    Field("SponsoringCompany", "Sponsoring company", "string"),

                    Field("SponsorshipTerms", "Sponsorship terms", "string")

                ]

            },

            [TniDocumentType.BankStatement] = new DocumentSemanticSchema

            {

                DocumentType = nameof(TniDocumentType.BankStatement),

                Description = "Bank statement containing account information and individual transactions.",

                ExtractionInstructions =

                    "Extract account holder, bank name, masked account information, statement period and statement generation date. " +

                    "Extract every relevant transaction separately. Preserve the actual transaction date, amount, debit or credit direction, " +

                    "reference, narration and currency. Do not confuse statement generation date with transaction date. " +

                    "A statement may be generated days or weeks after its transactions. " +

                    "Preserve negative debit signs when present. Never invent transactions. " +

                    "Return only the last four account digits, never the complete account number.",

                Fields =

                [

                    Field("AccountHolderName", "Account holder name", "string", true),

                    Field("BankName", "Bank name", "string"),

                    Field("BankAccountLast4", "Last four account digits", "string"),

                    Field("StatementPeriodStart", "Statement period start", "date"),

                    Field("StatementPeriodEnd", "Statement period end", "date"),

                    Field("StatementGeneratedAt", "Date or timestamp when the bank generated the statement", "date"),

                    Field("TransactionDate", "Actual date of an individual transaction", "date", repeatable: true),

                    Field("TransactionAmount", "Amount of an individual transaction preserving its sign", "decimal", repeatable: true),

                    Field("TransactionDirection", "Debit or credit direction", "string", repeatable: true),

                    Field("TransactionReference", "Transaction reference or identifier", "string", repeatable: true),

                    Field("TransactionDescription", "Transaction narration or description", "string", repeatable: true),

                    Field("Currency", "Transaction currency", "string", repeatable: true)

                ]

            },

            [TniDocumentType.ExamPaymentReceipt] = new DocumentSemanticSchema

            {

                DocumentType = nameof(TniDocumentType.ExamPaymentReceipt),

                Description = "Receipt or invoice confirming payment for a certification examination.",

                ExtractionInstructions =

                    "Identify candidate, examination, payment amount, transaction date and reference. " +

                    "Distinguish subtotal, tax and final total. Extract final amount actually paid. " +

                    "Do not treat an estimate as completed payment.",

                Fields =

                [

                    Field("CandidateName", "Candidate name", "string", true),

                    Field("CertificationName", "Certification name", "string"),

                    Field("Provider", "Exam provider", "string"),

                    Field("ExamCode", "Exam code", "string"),

                    Field("TransactionReference", "Payment reference", "string"),

                    Field("TransactionDate", "Actual payment date", "date", true),

                    Field("TransactionAmount", "Final amount paid", "decimal", true),

                    Field("Currency", "Payment currency", "string"),

                    Field("Subtotal", "Subtotal", "decimal"),

                    Field("TaxAmount", "Tax amount", "decimal"),

                    Field("PaymentStatus", "Explicit payment status", "string")

                ]

            },

            [TniDocumentType.ExamCertificate] = new DocumentSemanticSchema

            {

                DocumentType = nameof(TniDocumentType.ExamCertificate),

                Description = "Certification result or certificate issued after an examination.",

                ExtractionInstructions =

                    "Identify candidate, certification, provider, result and dates. " +

                    "Distinguish exam date from certificate issue date. Never copy certificate identifiers into ExamCode. " +

                    "Do not assume a pass unless explicitly supported.",

                Fields =

                [

                    Field("CandidateName", "Certified candidate name", "string", true),

                    Field("CertificationName", "Certification title", "string", true),

                    Field("Provider", "Issuing organization", "string"),

                    Field("ExamCode", "Explicit exam code", "string"),

                    Field("Result", "Explicit result", "string"),

                    Field("ExamDate", "Exam date", "date"),

                    Field("IssueDate", "Certificate issue date", "date", true),

                    Field("CertificateId", "Certificate ID", "string"),

                    Field("CredentialId", "Credential ID", "string"),

                    Field("CertificationNumber", "Certification number", "string"),

                    Field("ExpiryDate", "Expiry date", "date")

                ]

            }

        };

    public DocumentSemanticSchema GetSchema(TniDocumentType documentType)

    {

        if (!Schemas.TryGetValue(documentType, out var schema))

        {

            throw new NotSupportedException(

                $"No semantic extraction schema is defined for document type '{documentType}'.");

        }

        return schema;

    }

    private static DocumentSemanticFieldDefinition Field(

        string name,

        string description,

        string dataType,

        bool required = false,

        bool repeatable = false)

    {

        return new DocumentSemanticFieldDefinition

        {

            Name = name,

            Description = description,

            DataType = dataType,

            IsRequired = required,

            IsRepeatable = repeatable

        };

    }

}
