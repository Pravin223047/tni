using System.Globalization;

using System.Text.RegularExpressions;

using TNI.Application.Abstractions.Documents;

using TNI.Application.Features.DocumentIntelligence.DTOs;

using TNI.Domain.Enums;

namespace TNI.Application.Features.DocumentIntelligence.Services;

public sealed class DocumentDataNormalizer : IDocumentDataNormalizer

{

    public NormalizedDocumentData Normalize(

        TniDocumentType documentType,

        DocumentContent content)

    {

        ArgumentNullException.ThrowIfNull(content);

        var values = BuildValueDictionary(content);

        var bankTransactions = documentType == TniDocumentType.BankStatement

            ? BuildBankTransactionsFromTables(content.Tables)

            : [];

        if (documentType == TniDocumentType.BankStatement &&

            bankTransactions.Count == 0)

        {

            bankTransactions = BuildBankTransactionsFromOcrText(content.Text);

        }

        if (documentType == TniDocumentType.BankStatement &&

            bankTransactions.Count == 0)

        {

            bankTransactions = BuildBankTransactionsFromFields(content.Fields);

        }

        var data = new NormalizedDocumentData

        {

            DocumentType = documentType.ToString(),

            EmployeeId = Find(values, "employee id", "employee number"),

            EmployeeName = Find(values, "employee name", "employee full name"),

            CandidateName = Find(values, "candidate name", "student name", "candidate", "name"),

            AccountHolderName = Find(values, "account holder", "account holder name", "account name"),

            BankName = Find(values, "bank name", "bank"),

            BankAccountLast4 = FindAccountLast4(values),

            StatementPeriodStart = FindDate(values, "statement period start", "statement start date"),

            StatementPeriodEnd = FindDate(values, "statement period end", "statement end date"),

            StatementGeneratedAt = FindDate(values, "statement generated at", "generated on", "statement generation date"),

            BankTransactions = bankTransactions,

            CertificationName = Find(values, "certification name", "certification", "exam name"),

            Provider = Find(values, "provider", "certification provider", "exam provider", "vendor"),

            ExamCode = Find(values, "exam code", "exam id", "test code"),

            CertificateId = Find(values, "certificate id", "credential id", "certification number"),

            ApprovalReference = Find(values, "approval reference", "approval number", "reference number"),

            TransactionReference = Find(values, "transaction reference", "transaction id", "receipt number", "payment number"),

            TransactionDescription = Find(values, "transaction description", "transaction narration", "description"),

            TransactionDirection = Find(values, "transaction direction", "debit credit", "transaction type"),

            PaymentStatus = Find(values, "payment status", "payment state"),

            Result = Find(values, "result", "exam result", "certification status"),

            SponsoringCompany = Find(values, "sponsoring company", "sponsor", "company"),

            SponsorshipTerms = Find(values, "sponsorship terms", "terms and conditions"),

            ApprovalDate = FindDate(values, "approval date", "date of approval"),

            ExamDate = FindDate(values, "exam date", "date of exam"),

            IssueDate = FindDate(values, "issue date", "date issued"),

            ExpiryDate = FindDate(values, "expiry date", "expiration date", "certificate expiry date"),

            TransactionDate = FindDate(values, "transaction date", "payment date", "date"),

            ApprovedAmountText = Find(values, "approved amount text", "approved amount", "scholarship amount", "approval amount"),

            ApprovedAmount = FindAmount(values, "approved amount", "approved amount text", "scholarship amount", "approval amount"),

            TransactionAmount = FindAmount(values, "transaction amount", "amount paid", "total amount", "total", "payment amount"),

            Subtotal = FindAmount(values, "subtotal", "sub total"),

            TaxAmount = FindAmount(values, "tax amount", "tax"),

            Currency = Find(values, "currency"),

            OverallConfidence = CalculateAverageConfidence(content),

            AdditionalFields = FilterAdditionalFields(documentType, values)

        };

        return data with

        {

            MissingFields = GetMissingFields(documentType, data)

        };

    }

    private static IReadOnlyList<NormalizedBankTransaction>

        BuildBankTransactionsFromTables(

            IReadOnlyList<DocumentContentTable> tables)

    {

        var result = new List<NormalizedBankTransaction>();

        foreach (var table in tables)

        {

            var rows = table.Rows;

            for (var headerIndex = 0; headerIndex < rows.Count; headerIndex++)

            {

                var headers = rows[headerIndex]

                    .Select(NormalizeHeader)

                    .ToList();

                var dateColumn = FindColumn(

                    headers,

                    "date", "transactiondate", "valuedate", "postingdate");

                var debitColumn = FindColumn(

                    headers,

                    "debit", "debits", "withdrawal", "withdrawals", "dr");

                var creditColumn = FindColumn(

                    headers,

                    "credit", "credits", "deposit", "deposits", "cr");

                var amountColumn = FindColumn(

                    headers,

                    "amount", "transactionamount");

                var directionColumn = FindColumn(

                    headers,

                    "type", "transactiontype", "direction");

                var descriptionColumn = FindColumn(

                    headers,

                    "description", "narration", "particulars", "details");

                var referenceColumn = FindColumn(

                    headers,

                    "reference", "referencenumber", "transactionid", "chequeno");

                // Do not guess transaction direction from a table

                // that does not expose a recognizable debit/credit column.

                var hasFinancialColumns =

                    debitColumn >= 0 ||

                    creditColumn >= 0 ||

                    (amountColumn >= 0 && directionColumn >= 0);

                if (dateColumn < 0 || !hasFinancialColumns)

                {

                    continue;

                }

                for (var rowIndex = headerIndex + 1;

                     rowIndex < rows.Count;

                     rowIndex++)

                {

                    var row = rows[rowIndex];

                    var date = ParseDate(GetCell(row, dateColumn));

                    if (!date.HasValue)

                    {

                        continue;

                    }

                    decimal? amount = null;

                    string? direction = null;

                    if (debitColumn >= 0)

                    {

                        amount = ParseAmount(GetCell(row, debitColumn));

                        if (amount.HasValue && amount.Value != 0)

                        {

                            direction = "Debit";

                        }

                    }

                    if (!amount.HasValue && creditColumn >= 0)

                    {

                        amount = ParseAmount(GetCell(row, creditColumn));

                        if (amount.HasValue && amount.Value != 0)

                        {

                            direction = "Credit";

                        }

                    }

                    if (!amount.HasValue && amountColumn >= 0)

                    {

                        amount = ParseAmount(GetCell(row, amountColumn));

                        direction = GetCell(row, directionColumn);

                    }

                    if (!amount.HasValue || amount.Value == 0)

                    {

                        continue;

                    }

                    if (string.IsNullOrWhiteSpace(direction) &&

                        amount.Value < 0)

                    {

                        direction = "Debit";

                    }

                    result.Add(new NormalizedBankTransaction

                    {

                        TransactionDate = date,

                        TransactionAmount = amount,

                        TransactionDirection = direction,

                        TransactionDescription = GetCell(row, descriptionColumn),

                        TransactionReference = GetCell(row, referenceColumn)

                    });

                }

                if (result.Count > 0)

                {

                    break;

                }

            }

        }

        return result;

    }

    private static IReadOnlyList<NormalizedBankTransaction>

        BuildBankTransactionsFromOcrText(string? text)

    {

        if (string.IsNullOrWhiteSpace(text))

        {

            return [];

        }

        var lines = text

            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)

            .Select(x => x.Trim())

            .Where(x => !string.IsNullOrWhiteSpace(x))

            .ToList();

        var result = new List<NormalizedBankTransaction>();

        for (var i = 0; i < lines.Count; i++)

        {

            var posMatch = Regex.Match(

                lines[i],

                @"\bPOS\s+\S+\s+(?<reference>\d{4,})\s+" +

                @"(?<date>\d{1,2}[A-Z]{3}\d{2})",

                RegexOptions.IgnoreCase);

            if (!posMatch.Success)

            {

                continue;

            }

            var transactionDate = ParsePosDate(

                posMatch.Groups["date"].Value);

            if (!transactionDate.HasValue)

            {

                transactionDate = FindPreviousTransactionDate(lines, i);

            }

            if (!transactionDate.HasValue)

            {

                continue;

            }

            var reference = posMatch.Groups["reference"].Value;

            var descriptionParts = new List<string>();

            decimal? amount = null;

            // Read only a small window following the POS record.

            // This avoids accidentally reading statement summary values.

            var endIndex = Math.Min(lines.Count, i + 9);

            for (var j = i + 1; j < endIndex; j++)

            {

                var line = lines[j];

                // A new transaction or statement summary ends this record.

                if (Regex.IsMatch(

                    line,

                    @"^(STATEMENT SUMMARY|OPENING BALANCE|" +

                    @"CLOSING BAL|CLOSING BALANCE|DEBITS|CREDITS)\b",

                    RegexOptions.IgnoreCase))

                {

                    break;

                }

                // OCR can split the transaction time and merchant

                // description across two lines.

                var merchantLine = Regex.Replace(

                    line,

                    @"^\d{1,2}:\d{2}\s*",

                    "").Trim();

                // Skip the numeric transaction reference repeated

                // on the following line by the bank statement.

                if (Regex.IsMatch(merchantLine, @"^\d{8,}$"))

                {

                    continue;

                }

                // Ignore the transaction date repeated after the

                // reference line.

                if (ParseDate(merchantLine).HasValue)

                {

                    continue;

                }

                // Ignore the embedded POS date if it appears again.

                if (ParsePosDate(merchantLine).HasValue)

                {

                    continue;

                }

                var parsedAmount = ParseStandaloneAmount(merchantLine);

                if (parsedAmount.HasValue)

                {

                    amount = parsedAmount;

                    break;

                }

                if (!string.IsNullOrWhiteSpace(merchantLine))

                {

                    descriptionParts.Add(merchantLine);

                }

            }

            if (!amount.HasValue || amount.Value <= 0)

            {

                continue;

            }

            var description = string.Join(" ", descriptionParts);

            description = Regex.Replace(

                description,

                @"\s+",

                " ").Trim();

            if (string.IsNullOrWhiteSpace(description))

            {

                continue;

            }

            result.Add(new NormalizedBankTransaction

            {

                TransactionDate = transactionDate,

                TransactionAmount = amount.Value,

                TransactionDirection = "Debit",

                TransactionReference = reference,

                TransactionDescription = description,

                Currency = "INR"

            });

        }

        return result;

    }

    private static DateTime? ParsePosDate(string? value)

    {

        if (string.IsNullOrWhiteSpace(value))

        {

            return null;

        }

        return DateTime.TryParseExact(

            value.Trim().ToUpperInvariant(),

            "ddMMMyy",

            CultureInfo.InvariantCulture,

            DateTimeStyles.None,

            out var date)

            ? date.Date

            : null;

    }

    private static DateTime? FindPreviousTransactionDate(

        IReadOnlyList<string> lines,

        int currentIndex)

    {

        for (var i = currentIndex - 1;

             i >= Math.Max(0, currentIndex - 3);

             i--)

        {

            if (DateTime.TryParseExact(

                lines[i],

                ["dd/MM/yy", "d/M/yy", "dd-MM-yy"],

                CultureInfo.InvariantCulture,

                DateTimeStyles.None,

                out var date))

            {

                return date.Date;

            }

        }

        return null;

    }

    private static decimal? ParseStandaloneAmount(string value)

    {

        if (string.IsNullOrWhiteSpace(value))

        {

            return null;

        }

        var match = Regex.Match(

            value.Trim(),

            @"^(?:INR|RS\.?|₹)?\s*" +

            @"(?<amount>-?\d[\d,]*(?:\.\d{1,2})?)\s*$",

            RegexOptions.IgnoreCase);

        return match.Success

            ? ParseAmount(match.Groups["amount"].Value)

            : null;

    }

    private static int FindColumn(

        IReadOnlyList<string> headers,

        params string[] aliases)

    {

        for (var i = 0; i < headers.Count; i++)

        {

            if (aliases.Any(alias =>

                headers[i].Contains(

                    NormalizeHeader(alias),

                    StringComparison.OrdinalIgnoreCase)))

            {

                return i;

            }

        }

        return -1;

    }

    private static string NormalizeHeader(string? value)

    {

        if (string.IsNullOrWhiteSpace(value))

        {

            return string.Empty;

        }

        return Regex.Replace(

            value.ToLowerInvariant(),

            @"[^a-z0-9]",

            "");

    }

    private static string? GetCell(

        IReadOnlyList<string> row,

        int index)

    {

        return index >= 0 && index < row.Count

            ? row[index]?.Trim()

            : null;

    }

    private static IReadOnlyList<NormalizedBankTransaction>

        BuildBankTransactionsFromFields(

            IReadOnlyList<DocumentContentField> fields)

    {

        var names = new HashSet<string>(

            [

                "transactiondate",

                "transactionamount",

                "transactiondirection",

                "transactionreference",

                "transactiondescription",

                "currency"

            ],

            StringComparer.OrdinalIgnoreCase);

        var grouped = fields

            .Where(x => names.Contains(NormalizeHeader(x.Name)))

            .GroupBy(x => NormalizeHeader(x.Name))

            .ToDictionary(

                x => x.Key,

                x => x.Select(y => y.Value?.Trim()).ToList(),

                StringComparer.OrdinalIgnoreCase);

        var dates = GetRepeated(grouped, "transactiondate");

        var amounts = GetRepeated(grouped, "transactionamount");

        var directions = GetRepeated(grouped, "transactiondirection");

        var references = GetRepeated(grouped, "transactionreference");

        var descriptions = GetRepeated(grouped, "transactiondescription");

        var currencies = GetRepeated(grouped, "currency");

        var count = new[]

        {

            dates.Count,

            amounts.Count,

            directions.Count,

            references.Count,

            descriptions.Count,

            currencies.Count

        }.Max();

        var result = new List<NormalizedBankTransaction>();

        for (var i = 0; i < count; i++)

        {

            var amount = ParseAmount(GetAt(amounts, i));

            var direction = GetAt(directions, i);

            if (string.IsNullOrWhiteSpace(direction) &&

                amount.HasValue && amount.Value < 0)

            {

                direction = "Debit";

            }

            result.Add(new NormalizedBankTransaction

            {

                TransactionDate = ParseDate(GetAt(dates, i)),

                TransactionAmount = amount,

                TransactionDirection = direction,

                TransactionReference = GetAt(references, i),

                TransactionDescription = GetAt(descriptions, i),

                Currency = GetAt(currencies, i)

            });

        }

        return result;

    }

    private static List<string?> GetRepeated(

        IReadOnlyDictionary<string, List<string?>> values,

        string name)

    {

        return values.TryGetValue(name, out var result)

            ? result

            : [];

    }

    private static string? GetAt(

        IReadOnlyList<string?> values,

        int index)

    {

        return index < values.Count ? values[index] : null;

    }

    private static Dictionary<string, string> BuildValueDictionary(

        DocumentContent content)

    {

        var values = new Dictionary<string, string>(

            StringComparer.OrdinalIgnoreCase);

        foreach (var field in content.Fields)

        {

            AddValue(values, field.Name, field.Value);

        }

        foreach (var line in content.Text.Split(

            ['\r', '\n'],

            StringSplitOptions.RemoveEmptyEntries))

        {

            var match = Regex.Match(

                line,

                @"^\s*([^:\r\n]{2,60})\s*:\s*(.*?)\s*$");

            if (match.Success)

            {

                AddValue(

                    values,

                    match.Groups[1].Value,

                    match.Groups[2].Value);

            }

        }

        return values;

    }

    private static void AddValue(

        IDictionary<string, string> values,

        string key,

        string? value)

    {

        var normalizedKey = NormalizeHeader(key);

        var normalizedValue = value?.Trim();

        if (!string.IsNullOrWhiteSpace(normalizedKey) &&

            !string.IsNullOrWhiteSpace(normalizedValue) &&

            !values.ContainsKey(normalizedKey))

        {

            values[normalizedKey] = normalizedValue;

        }

    }

    private static string? Find(

        IReadOnlyDictionary<string, string> values,

        params string[] aliases)

    {

        foreach (var alias in aliases)

        {

            if (values.TryGetValue(NormalizeHeader(alias), out var value))

            {

                return value;

            }

        }

        return null;

    }

    private static DateTime? FindDate(

        IReadOnlyDictionary<string, string> values,

        params string[] aliases)

    {

        return ParseDate(Find(values, aliases));

    }

    private static DateTime? ParseDate(string? value)

    {

        if (string.IsNullOrWhiteSpace(value))

        {

            return null;

        }

        string[] formats =

        [

            "dd/MM/yyyy", "d/M/yyyy",

            "MM/dd/yyyy", "M/d/yyyy",

            "dd-MM-yyyy", "d-M-yyyy",

            "yyyy-MM-dd",

            "dd/MM/yy", "d/M/yy"

        ];

        if (DateTime.TryParseExact(

            value.Trim(),

            formats,

            CultureInfo.InvariantCulture,

            DateTimeStyles.None,

            out var exact))

        {

            return exact.Date;

        }

        return DateTime.TryParse(

            value,

            CultureInfo.InvariantCulture,

            DateTimeStyles.None,

            out var parsed)

            ? parsed.Date

            : null;

    }

    private static decimal? FindAmount(

        IReadOnlyDictionary<string, string> values,

        params string[] aliases)

    {

        return ParseAmount(Find(values, aliases));

    }

    private static decimal? ParseAmount(string? value)

    {

        if (string.IsNullOrWhiteSpace(value))

        {

            return null;

        }

        var cleaned = Regex.Replace(value, @"[^\d,.\-]", "");

        if (string.IsNullOrWhiteSpace(cleaned))

        {

            return null;

        }

        var comma = cleaned.LastIndexOf(',');

        var dot = cleaned.LastIndexOf('.');

        if (comma >= 0 && dot >= 0)

        {

            var separator = Math.Max(comma, dot);

            var decimalPart = cleaned[(separator + 1)..];

            if (decimalPart.Length is < 1 or > 2)

            {

                return null;

            }

            cleaned = Regex.Replace(

                cleaned[..separator],

                @"[,\.]",

                "") + "." + decimalPart;

        }

        else if (comma >= 0)

        {

            var decimalPart = cleaned[(comma + 1)..];

            if (decimalPart.Length == 3)

            {

                cleaned = cleaned.Replace(",", "");

            }

            else if (decimalPart.Length is 1 or 2)

            {

                cleaned = cleaned.Replace(',', '.');

            }

            else

            {

                return null;

            }

        }

        else if (dot >= 0)

        {

            var decimalPart = cleaned[(dot + 1)..];

            if (decimalPart.Length == 3)

            {

                cleaned = cleaned.Replace(".", "");

            }

            else if (decimalPart.Length is < 1 or > 2)

            {

                return null;

            }

        }

        return decimal.TryParse(

            cleaned,

            NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,

            CultureInfo.InvariantCulture,

            out var amount)

            ? amount

            : null;

    }

    private static string? FindAccountLast4(

        IReadOnlyDictionary<string, string> values)

    {

        var explicitLast4 = Find(

            values,

            "bank account last 4",

            "account last 4",

            "account last four digits");

        if (!string.IsNullOrWhiteSpace(explicitLast4))

        {

            var digits = Regex.Replace(explicitLast4, @"\D", "");

            if (digits.Length == 4)

            {

                return digits;

            }

        }

        var account = Find(

            values,

            "account number",

            "bank account number",

            "account");

        if (string.IsNullOrWhiteSpace(account))

        {

            return null;

        }

        var accountDigits = Regex.Replace(account, @"\D", "");

        return accountDigits.Length >= 4

            ? accountDigits[^4..]

            : null;

    }

    private static IReadOnlyDictionary<string, string> FilterAdditionalFields(

        TniDocumentType documentType,

        IReadOnlyDictionary<string, string> values)

    {

        var allowed = documentType switch

        {

            TniDocumentType.ScholarshipApprovalLetter => new HashSet<string>(

                [

                    "employeeid", "employeename", "certificationname", "provider",

                    "examcode", "approvalreference", "approvedamount",

                    "approvedamounttext", "currency", "issuedate", "approvaldate",

                    "expirydate", "sponsoringcompany", "sponsorshipterms"

                ],

                StringComparer.OrdinalIgnoreCase),

            TniDocumentType.BankStatement => new HashSet<string>(

                [

                    "accountholdername", "bankname", "bankaccountlast4",

                    "statementperiodstart", "statementperiodend",

                    "statementgeneratedat", "transactiondate",

                    "transactionamount", "transactiondirection",

                    "transactionreference", "transactiondescription", "currency"

                ],

                StringComparer.OrdinalIgnoreCase),

            TniDocumentType.ExamPaymentReceipt => new HashSet<string>(

                [

                    "candidatename", "certificationname", "provider", "examcode",

                    "transactionreference", "transactiondate", "transactionamount",

                    "currency", "subtotal", "taxamount", "paymentstatus"

                ],

                StringComparer.OrdinalIgnoreCase),

            TniDocumentType.ExamCertificate => new HashSet<string>(

                [

                    "candidatename", "certificationname", "provider", "examcode",

                    "result", "examdate", "issuedate", "certificateid",

                    "credentialid", "certificationnumber", "expirydate"

                ],

                StringComparer.OrdinalIgnoreCase),

            _ => new HashSet<string>(StringComparer.OrdinalIgnoreCase)

        };

        return values

            .Where(x => allowed.Contains(x.Key))

            .ToDictionary(

                x => x.Key,

                x => x.Value,

                StringComparer.OrdinalIgnoreCase);

    }

    private static double? CalculateAverageConfidence(DocumentContent content)

    {

        var scores = content.Fields

            .Where(x => x.Confidence.HasValue)

            .Select(x => x.Confidence!.Value)

            .ToList();

        return scores.Count == 0 ? null : scores.Average();

    }

    private static IReadOnlyList<string> GetMissingFields(

        TniDocumentType documentType,

        NormalizedDocumentData data)

    {

        var required = documentType switch

        {

            TniDocumentType.ScholarshipApprovalLetter =>

                new[] { "EmployeeId", "EmployeeName", "CertificationName", "ApprovedAmount" },

            TniDocumentType.BankStatement =>

                new[] { "AccountHolderName" },

            TniDocumentType.ExamPaymentReceipt =>

                new[] { "CandidateName", "TransactionAmount", "TransactionDate" },

            TniDocumentType.ExamCertificate =>

                new[] { "CandidateName", "CertificationName", "IssueDate" },

            _ => []

        };

        return required.Where(field => field switch

        {

            "EmployeeId" => string.IsNullOrWhiteSpace(data.EmployeeId),

            "EmployeeName" => string.IsNullOrWhiteSpace(data.EmployeeName),

            "CertificationName" => string.IsNullOrWhiteSpace(data.CertificationName),

            "ApprovedAmount" => data.ApprovedAmount is null,

            "AccountHolderName" => string.IsNullOrWhiteSpace(data.AccountHolderName),

            "CandidateName" => string.IsNullOrWhiteSpace(data.CandidateName),

            "TransactionAmount" => data.TransactionAmount is null,

            "TransactionDate" => data.TransactionDate is null,

            "IssueDate" => data.IssueDate is null,

            _ => true

        }).ToList();

    }

}
