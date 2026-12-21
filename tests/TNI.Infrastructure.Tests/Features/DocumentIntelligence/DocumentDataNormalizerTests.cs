using TNI.Application.Abstractions.Documents;

using TNI.Application.Features.DocumentIntelligence.DTOs;

using TNI.Application.Features.DocumentIntelligence.Services;

using TNI.Domain.Enums;

using Xunit;

namespace TNI.Infrastructure.Tests.Features.DocumentIntelligence;

public sealed class DocumentDataNormalizerTests

{

    private readonly DocumentDataNormalizer _normalizer = new();

    [Fact]

    public void Normalize_ScholarshipLetter_ExtractsApprovalDetails()

    {

        var extraction = CreateExtraction(

            ("Employee ID", "EMP-2026-001", 0.99),

            ("Employee Name", "Pravin Kshirsagar", 0.99),

            ("Certification Name", "Azure Developer Associate", 0.98),

            ("Approval Reference", "SCH-2026-001", 0.97),

            ("Approved Amount", "5000", 0.96));

        var result = _normalizer.Normalize(

            TniDocumentType.ScholarshipApprovalLetter,

            extraction);

        Assert.Equal("EMP-2026-001", result.EmployeeId);

        Assert.Equal("Pravin Kshirsagar", result.EmployeeName);

        Assert.Equal("Azure Developer Associate", result.CertificationName);

        Assert.Equal("SCH-2026-001", result.ApprovalReference);

        Assert.Equal(5000m, result.ApprovedAmount);

        Assert.Empty(result.MissingFields);

    }

    [Fact]

    public void Normalize_BankStatement_MasksAccountNumber()

    {

        var extraction = CreateExtraction(

            ("Account Holder", "Pravin Kshirsagar", 0.98),

            ("Account Number", "123456789012", 0.97));

        var result = _normalizer.Normalize(

            TniDocumentType.BankStatement,

            extraction);

        Assert.Equal("Pravin Kshirsagar", result.AccountHolderName);

        Assert.Equal("9012", result.BankAccountLast4);

        Assert.Null(result.TransactionAmount);

    }

    [Fact]

    public void Normalize_BankStatement_IdentifiesPositiveDebitFromDebitColumn()

    {

        var extraction = CreateBankStatement(

            ["Date", "Narration", "Debits", "Credits", "Balance"],

            ["2026-10-11", "PEARSON VUE EXAM PAYMENT", "2870.35", "", "354.43"]);

        var result = _normalizer.Normalize(

            TniDocumentType.BankStatement,

            extraction);

        var transaction = Assert.Single(result.BankTransactions);

        Assert.Equal(new DateTime(2026, 10, 11), transaction.TransactionDate);

        Assert.Equal(2870.35m, transaction.TransactionAmount);

        Assert.Equal("Debit", transaction.TransactionDirection);

        Assert.Equal(

            "PEARSON VUE EXAM PAYMENT",

            transaction.TransactionDescription);

    }

    [Fact]

    public void Normalize_HdfcBankStatementOcr_ExtractsPosDebitTransaction()

    {

        var extraction = new DocumentContent

        {

            Text = """

            HDFC BANK

            MR PRAVIN MANOHAR KSHIRSAGAR

            From : 11/10/2026

            To : 11/10/2026

            Statement of account

            11/10/26

            POS 223487XXXXXX7799 414172 11OCT26 10:2

            6:46 BLOOMINGTON WL -WUE*TESTING EXAM

            0000000000414172

            11/10/26

            2,870.35

            354.43

            STATEMENT SUMMARY :-

            Opening Balance

            Dr Count

            Cr Count

            Debits

            Credits

            Closing Bal

            31,429.08

            19

            0

            31,074.65

            0.00

            354.43

            Generated On: 11-Oct-2026 13:12

            """,

            Tables =

            [

                new DocumentContentTable

            {

                RowCount = 2,

                ColumnCount = 2,

                Rows =

                [

                    ["Opening Balance", "Dr Count"],

                    ["31,429.08", "19"]

                ]

            }

            ]

        };

        var result = _normalizer.Normalize(

            TniDocumentType.BankStatement,

            extraction);

        var transaction = Assert.Single(result.BankTransactions);

        Assert.Equal(

            new DateTime(2026, 10, 11),

            transaction.TransactionDate);

        Assert.Equal(2870.35m, transaction.TransactionAmount);

        Assert.Equal("Debit", transaction.TransactionDirection);

        Assert.Equal("414172", transaction.TransactionReference);

        Assert.Contains(

            "BLOOMINGTON WL -WUE*TESTING EXAM",

            transaction.TransactionDescription);

        Assert.Equal("INR", transaction.Currency);

    }

    [Fact]

    public void Normalize_HdfcBankStatement_ExtractsPosDebitFromOcrText()

    {

        var extraction = new DocumentContent

        {

            Text = """

            HDFC BANK

            MR PRAVIN MANOHAR KSHIRSAGAR

            From : 11/10/2026

            To : 11/10/2026

            Statement of account

            11/10/26

            POS 223487XXXXXX7799 414172 11OCT26 10:2

            6:46 BLOOMINGTON WL -WUE*TESTING EXAM

            0000000000414172

            11/10/26

            2,870.35

            354.43

            STATEMENT SUMMARY :-

            Opening Balance

            31,429.08

            Debits

            31,074.65

            Closing Bal

            354.43

            Generated On: 11-Oct-2026 13:12

            """

        };

        var result = _normalizer.Normalize(

            TniDocumentType.BankStatement,

            extraction);

        var transaction = Assert.Single(result.BankTransactions);

        Assert.Equal(

            new DateTime(2026, 10, 11),

            transaction.TransactionDate);

        Assert.Equal(2870.35m, transaction.TransactionAmount);

        Assert.Equal("Debit", transaction.TransactionDirection);

        Assert.Equal("414172", transaction.TransactionReference);

        Assert.Equal(

            "BLOOMINGTON WL -WUE*TESTING EXAM",

            transaction.TransactionDescription);

    }

    [Fact]

    public void Normalize_BankStatement_IdentifiesPositiveCreditFromCreditColumn()

    {

        var extraction = CreateBankStatement(

            ["Date", "Narration", "Debits", "Credits", "Balance"],

            ["2026-10-11", "SALARY CREDIT", "", "50000.00", "50354.43"]);

        var result = _normalizer.Normalize(

            TniDocumentType.BankStatement,

            extraction);

        var transaction = Assert.Single(result.BankTransactions);

        Assert.Equal(50000m, transaction.TransactionAmount);

        Assert.Equal("Credit", transaction.TransactionDirection);

    }

    [Fact]

    public void Normalize_BankStatement_ExtractsMultipleTransactions()

    {

        var extraction = CreateBankStatement(

            ["Date", "Narration", "Debits", "Credits", "Balance"],

            ["2026-10-10", "ONLINE PURCHASE", "1200.00", "", "40000.00"],

            ["2026-10-11", "PEARSON VUE EXAM PAYMENT", "2870.35", "", "37129.65"],

            ["2026-10-12", "SALARY CREDIT", "", "50000.00", "87129.65"]);

        var result = _normalizer.Normalize(

            TniDocumentType.BankStatement,

            extraction);

        Assert.Equal(3, result.BankTransactions.Count);

        Assert.Equal(1200m, result.BankTransactions[0].TransactionAmount);

        Assert.Equal("Debit", result.BankTransactions[0].TransactionDirection);

        Assert.Equal(2870.35m, result.BankTransactions[1].TransactionAmount);

        Assert.Equal("Debit", result.BankTransactions[1].TransactionDirection);

        Assert.Equal(50000m, result.BankTransactions[2].TransactionAmount);

        Assert.Equal("Credit", result.BankTransactions[2].TransactionDirection);

    }

    [Fact]

    public void Normalize_BankStatement_NullHeader_DoesNotThrow()

    {

        string[] headers = ["Date", null!, "Debit"];

        var table = new DocumentContentTable

        {

            RowCount = 2,

            ColumnCount = 3,

            Rows =

            [

                headers,

                ["2026-10-11", "PEARSON VUE EXAM PAYMENT", "2870.35"]

            ]

        };

        var extraction = new DocumentContent

        {

            Tables = [table]

        };

        var result = _normalizer.Normalize(

            TniDocumentType.BankStatement,

            extraction);

        var transaction = Assert.Single(result.BankTransactions);

        Assert.Equal(2870.35m, transaction.TransactionAmount);

        Assert.Equal("Debit", transaction.TransactionDirection);

    }

    [Fact]

    public void Normalize_BankStatement_UnknownHeaders_DoesNotGuessDirection()

    {

        var extraction = CreateBankStatement(

            ["Date", "Description", "Amount"],

            ["2026-10-11", "PEARSON VUE EXAM PAYMENT", "2870.35"]);

        var result = _normalizer.Normalize(

            TniDocumentType.BankStatement,

            extraction);

        var transaction = Assert.Single(result.BankTransactions);

        Assert.Equal(2870.35m, transaction.TransactionAmount);

        Assert.Null(transaction.TransactionDirection);

    }

    [Fact]

    public void Normalize_BankStatement_RepeatedNormalizationProducesSameTransactions()

    {

        var extraction = CreateBankStatement(

            ["Date", "Narration", "Debits", "Credits", "Balance"],

            ["2026-10-10", "ONLINE PURCHASE", "1200.00", "", "40000.00"],

            ["2026-10-11", "PEARSON VUE EXAM PAYMENT", "2870.35", "", "37129.65"]);

        var first = _normalizer.Normalize(

            TniDocumentType.BankStatement,

            extraction);

        var second = _normalizer.Normalize(

            TniDocumentType.BankStatement,

            extraction);

        Assert.Equal(

            first.BankTransactions,

            second.BankTransactions);

    }

    [Fact]

    public void Normalize_ExamReceipt_ExtractsPaymentDetails()

    {

        var extraction = CreateExtraction(

            ("Candidate Name", "Pravin Kshirsagar", 0.98),

            ("Payment Amount", "5000", 0.97),

            ("Payment Date", "2026-12-10", 0.96),

            ("Transaction Reference", "TXN123456", 0.95));

        var result = _normalizer.Normalize(

            TniDocumentType.ExamPaymentReceipt,

            extraction);

        Assert.Equal("Pravin Kshirsagar", result.CandidateName);

        Assert.Equal(5000m, result.TransactionAmount);

        Assert.Equal(new DateTime(2026, 12, 10), result.TransactionDate);

        Assert.Equal("TXN123456", result.TransactionReference);

        Assert.Empty(result.MissingFields);

    }

    [Fact]

    public void Normalize_ExamCertificate_ExtractsCertificationDetails()

    {

        var extraction = CreateExtraction(

            ("Candidate Name", "Pravin Kshirsagar", 0.98),

            ("Certification Name", "Azure Developer Associate", 0.97),

            ("Issue Date", "2026-12-10", 0.96),

            ("Provider", "Microsoft", 0.95));

        var result = _normalizer.Normalize(

            TniDocumentType.ExamCertificate,

            extraction);

        Assert.Equal("Pravin Kshirsagar", result.CandidateName);

        Assert.Equal("Azure Developer Associate", result.CertificationName);

        Assert.Equal("Microsoft", result.Provider);

        Assert.Equal(new DateTime(2026, 12, 10), result.IssueDate);

        Assert.Empty(result.MissingFields);

    }

    [Fact]

    public void Normalize_MissingRequiredFields_ReportsMissingFields()

    {

        var extraction = CreateExtraction(

            ("Provider", "Microsoft", 0.90));

        var result = _normalizer.Normalize(

            TniDocumentType.ExamCertificate,

            extraction);

        Assert.Contains("CandidateName", result.MissingFields);

        Assert.Contains("CertificationName", result.MissingFields);

        Assert.Contains("IssueDate", result.MissingFields);

    }

    [Fact]

    public void Normalize_NoConfidenceValues_ReturnsNullConfidence()

    {

        var extraction = new DocumentContent

        {

            Text = "Test document"

        };

        var result = _normalizer.Normalize(

            TniDocumentType.ExamCertificate,

            extraction);

        Assert.Null(result.OverallConfidence);

    }

    [Theory]

    [InlineData("5,000", 5000)]

    [InlineData("5,000.50", 5000.50)]

    [InlineData("5.000,50", 5000.50)]

    [InlineData("5000.50", 5000.50)]

    [InlineData("5000", 5000)]

    public void Normalize_ParsesMonetaryFormatsCorrectly(

        string input,

        decimal expected)

    {

        var extraction = CreateExtraction(

            ("Candidate Name", "Test Candidate", 0.98),

            ("Payment Amount", input, 0.97),

            ("Payment Date", "2026-12-10", 0.96));

        var result = _normalizer.Normalize(

            TniDocumentType.ExamPaymentReceipt,

            extraction);

        Assert.Equal(expected, result.TransactionAmount);

    }

    private static DocumentContent CreateBankStatement(

        string[] headers,

        params string[][] transactionRows)

    {

        var rows = new List<IReadOnlyList<string>>

        {

            headers

        };

        rows.AddRange(transactionRows);

        var table = new DocumentContentTable

        {

            RowCount = rows.Count,

            ColumnCount = headers.Length,

            Rows = rows

        };

        return new DocumentContent

        {

            Text = "Bank statement transaction table",

            Tables = [table]

        };

    }

    private static DocumentContent CreateExtraction(

        params (string Name, string Value, double Confidence)[] fields)

    {

        return new DocumentContent

        {

            Text = string.Join(

                Environment.NewLine,

                fields.Select(field =>

                    $"{field.Name}: {field.Value}")),

            Fields = fields.Select(field =>

                new DocumentContentField

                {

                    Name = field.Name,

                    Value = field.Value,

                    Confidence = field.Confidence

                }).ToList()

        };

    }

}
