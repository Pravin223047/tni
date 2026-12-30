using System.Security.Cryptography;

using System.Text;

using System.Text.Json;

using System.Text.RegularExpressions;
using MediatR;
using TNI.Application.Features.Assessment.Events;

using TNI.Application.Abstractions.Identity;

using TNI.Application.Abstractions.Persistence;

using TNI.Application.Abstractions.Policy;

using TNI.Application.Features.Assessment.Models;

using TNI.Application.Features.DocumentIntelligence.DTOs;

using TNI.Application.Features.Policy.Models;

using TNI.Domain.Entities;

using TNI.Domain.Enums;

namespace TNI.Application.Features.Assessment.Services;

public sealed class ApplicationAssessmentService

    : IApplicationAssessmentService, ISystemApplicationAssessmentService

{

    private const string PolicyVersion =

        "YASH-INDIA-2025-REV2.1-POC-3";

    private static readonly JsonSerializerOptions JsonOptions = AssessmentJsonSerializerOptions.Create();

    private readonly ITniApplicationRepository _applicationRepository;

    private readonly ITniApplicationDocumentRepository _documentRepository;

    private readonly ITniDocumentExtractionRepository _extractionRepository;

    private readonly ITniNormalizedDocumentExtractionRepository _normalizedRepository;

    private readonly ITniApplicationAssessmentRepository _assessmentRepository;

    private readonly ICurrentEmployeeService _currentEmployeeService;

    private readonly IPolicyEvaluator _policyEvaluator;

    private readonly IPublisher _publisher;

    public ApplicationAssessmentService(

        ITniApplicationRepository applicationRepository,

        ITniApplicationDocumentRepository documentRepository,

        ITniDocumentExtractionRepository extractionRepository,

        ITniNormalizedDocumentExtractionRepository normalizedRepository,

        ITniApplicationAssessmentRepository assessmentRepository,

        ICurrentEmployeeService currentEmployeeService,

        IPolicyEvaluator policyEvaluator,

        IPublisher publisher)

    {

        _applicationRepository = applicationRepository;

        _documentRepository = documentRepository;

        _extractionRepository = extractionRepository;

        _normalizedRepository = normalizedRepository;

        _assessmentRepository = assessmentRepository;

        _currentEmployeeService = currentEmployeeService;

        _policyEvaluator = policyEvaluator;

        _publisher = publisher;

    }

    public async Task<ApplicationAssessmentResult> AssessAsync(

        Guid applicationId,

        CancellationToken cancellationToken = default)

    {

        if (applicationId == Guid.Empty)

        {

            throw new ArgumentException(

                "A valid application ID is required.",

                nameof(applicationId));

        }

        var employee = await _currentEmployeeService
            .GetCurrentEmployeeAsync(cancellationToken);

        var application = await _applicationRepository.GetByIdAsync(applicationId, cancellationToken);
        if (application is null || application.EmployeeUserId != employee.UserId)
            throw new KeyNotFoundException("The requested application was not found.");

        return await AssessCoreAsync(application, employee.EmployeeId, "Employee", string.Empty, cancellationToken);
    }

    // Trusted internal entry point for durable workers. Never exposed by an HTTP endpoint.
    public async Task<ApplicationAssessmentResult> AssessAsSystemAsync(
        Guid applicationId, string correlationId, CancellationToken cancellationToken = default)
    {
        if (applicationId == Guid.Empty) throw new ArgumentException("A valid application ID is required.", nameof(applicationId));
        var application = await _applicationRepository.GetByIdAsync(applicationId, cancellationToken)
            ?? throw new KeyNotFoundException("The requested application was not found.");
        if (string.IsNullOrWhiteSpace(correlationId))
            throw new ArgumentException("A correlation ID is required for system assessment.", nameof(correlationId));
        return await AssessCoreAsync(application, application.EmployeeId, "System", correlationId.Trim(), cancellationToken);
    }

    private async Task<ApplicationAssessmentResult> AssessCoreAsync(
        TniApplication application, string employeeId, string actorRole, string correlationId, CancellationToken cancellationToken)
    {
        var applicationId = application.Id;
        if (application.Status is TniApplicationStatus.Approved or TniApplicationStatus.Rejected
            or TniApplicationStatus.Draft)
            throw new InvalidOperationException("Closed or draft claims cannot be reassessed.");

        var findings = new List<AssessmentFinding>();

        var documents = await _documentRepository.GetByApplicationIdAsync(

            applicationId,

            cancellationToken);

        // Effective evidence per type: a verified pending replacement is the
        // latest evidence even before activation finishes; otherwise current.
        // Legacy duplicate current rows resolve deterministically to the
        // verified highest version instead of dictionary last-write-wins.
        var currentDocuments = documents
            .Where(x => x.IsCurrent || (x.IsPendingReplacement &&
                x.VerificationStatus == DocumentVerificationStatus.Verified))
            .GroupBy(x => x.DocumentType)
            .Select(group => group
                .OrderByDescending(x => x.IsPendingReplacement)
                .ThenByDescending(x => x.VerificationStatus == DocumentVerificationStatus.Verified)
                .ThenByDescending(x => x.VersionNumber)
                .ThenByDescending(x => x.UpdatedAt)
                .First())
            .ToList();

        var normalizedDocuments =

            new Dictionary<TniDocumentType, NormalizedDocumentData>();

        var documentIds =

            new Dictionary<TniDocumentType, Guid>();

        var extractionReferences =

            new List<AssessmentExtractionReference>();

        foreach (var document in currentDocuments)

        {

            cancellationToken.ThrowIfCancellationRequested();

            var reference = new AssessmentExtractionReference

            {

                DocumentType = document.DocumentType.ToString(),

                DocumentId = document.Id,

                VersionNumber = document.VersionNumber,

                VerificationStatus = document.VerificationStatus.ToString(),

                VerificationNotes = document.VerificationNotes

            };

            extractionReferences.Add(reference);

            // Preserve the best evidence ever extracted for this exact
            // document version. A later poorer reanalysis must not erase a
            // previously matched bank debit or other verified evidence.
            var extractions = await _extractionRepository.GetByDocumentIdAsync(
                document.Id, cancellationToken);
            if (extractions.Count == 0)
            {
                AddFinding(findings, "DOCUMENT_NOT_ANALYZED", "Document analysis",
                    $"{DocumentTypeName(document.DocumentType)} has not been analysed yet.",
                    AssessmentFindingSeverity.RequiresReview, document.Id);
                continue;
            }
            var candidates = new List<(TniDocumentExtraction Extraction,
                TniNormalizedDocumentExtraction Normalized, NormalizedDocumentData Data, int Score)>();
            foreach (var candidateExtraction in extractions)
            {
                var candidateNormalized = await _normalizedRepository.GetByExtractionIdAsync(
                    candidateExtraction.Id, cancellationToken);
                if (candidateNormalized is null) continue;
                NormalizedDocumentData? candidateData;
                try
                {
                    candidateData = JsonSerializer.Deserialize<NormalizedDocumentData>(
                        candidateNormalized.NormalizedDataJson, JsonOptions);
                }
                catch (JsonException) { continue; }
                if (candidateData is null) continue;
                candidates.Add((candidateExtraction, candidateNormalized, candidateData,
                    EvidenceScore(candidateData, candidateNormalized.OverallConfidence)));
            }
            if (candidates.Count == 0)
            {
                AddFinding(findings, "NORMALIZED_DATA_MISSING", "Document analysis",
                    $"{DocumentTypeName(document.DocumentType)} could not be read clearly enough for assessment.",
                    AssessmentFindingSeverity.RequiresReview, document.Id);
                continue;
            }
            var best = candidates
                .OrderByDescending(x => x.Score)
                .ThenByDescending(x => x.Extraction.AnalyzedAt)
                .First();
            var extraction = best.Extraction;
            var normalized = best.Normalized;
            var data = best.Data;
            reference = reference with
            {
                ExtractionId = extraction.Id,
                NormalizedExtractionId = normalized.Id
            };
            extractionReferences[^1] = reference;

            normalizedDocuments[document.DocumentType] = data;

            documentIds[document.DocumentType] = document.Id;

            if (normalized.OverallConfidence is < 0.70)

            {

                AddFinding(

                    findings,

                    "LOW_EXTRACTION_CONFIDENCE",

                    "Extraction confidence",

                    $"Some details in the {DocumentTypeName(document.DocumentType).ToLowerInvariant()} could not be read clearly.",

                    document.VerificationStatus == DocumentVerificationStatus.Verified
                        ? AssessmentFindingSeverity.Information
                        : AssessmentFindingSeverity.RequiresReview,

                    document.Id);

            }

            foreach (var missingField in data.MissingFields)

            {

                AddFinding(

                    findings,

                    "DOCUMENT_FIELD_MISSING",

                    DocumentTypeName(document.DocumentType),

                    $"The {missingField} detail could not be read from the {DocumentTypeName(document.DocumentType).ToLowerInvariant()}.",

                    document.VerificationStatus == DocumentVerificationStatus.Verified
                        ? AssessmentFindingSeverity.Information
                        : AssessmentFindingSeverity.Warning,

                    document.Id);

            }

        }

        // Generate a deterministic fingerprint from application inputs

        // and the exact extraction versions used.

        var evidenceFingerprint = CreateEvidenceFingerprint(

            application,

            employeeId,

            extractionReferences);

        // Reuse an existing snapshot when evidence and policy are unchanged.

        var existingSnapshot =

            await _assessmentRepository.GetByFingerprintAsync(

                applicationId,

                evidenceFingerprint,

                PolicyVersion,

                cancellationToken);

        if (existingSnapshot is not null)

        {

            await _publisher.Publish(
                new AssessmentCompletedNotification(existingSnapshot.Id, applicationId, actorRole, correlationId),
                cancellationToken);

            var reused = DeserializeAssessment(existingSnapshot.AssessmentJson);
            reused.AssessmentId = existingSnapshot.Id;
            return reused;

        }

        // Required reimbursement documents.

        var requiredTypes = new[]

        {

            TniDocumentType.SponsorshipApprovalLetter,

            TniDocumentType.ExamPaymentReceipt,

            TniDocumentType.ExamCertificate

        };

        foreach (var requiredType in requiredTypes)

        {

            if (!normalizedDocuments.ContainsKey(requiredType))

            {

                AddFinding(

                    findings,

                    "REQUIRED_DOCUMENT_MISSING",

                    "Document completeness",

                    $"Required document missing or not successfully analysed: {DocumentTypeName(requiredType)}.",

                    AssessmentFindingSeverity.RequiresReview);

            }

        }

        // Bank statement is required payment evidence for every claim.
        if (!normalizedDocuments.ContainsKey(TniDocumentType.BankStatement))
        {
            AddFinding(findings, "BANK_STATEMENT_NOT_AVAILABLE", "Payment evidence",
                "No analysed bank statement is available for payment verification.",
                AssessmentFindingSeverity.RequiresReview);
        }

        var sponsorship = GetDocument(

            normalizedDocuments,

            TniDocumentType.SponsorshipApprovalLetter);

        var receipt = GetDocument(

            normalizedDocuments,

            TniDocumentType.ExamPaymentReceipt);

        var certificate = GetDocument(

            normalizedDocuments,

            TniDocumentType.ExamCertificate);

        var bankStatement = GetDocument(

            normalizedDocuments,

            TniDocumentType.BankStatement);

        // Employee identity validation.

        ValidateEmployeeIdentity(

            employeeId,

            application.EmployeeId,

            normalizedDocuments,

            findings);

        // Certification consistency.

        ValidateCertification(

            application.CertificationName,

            application.ExamCode,

            normalizedDocuments,

            findings);

        // Sponsorship amount versus payment evidence.

        ValidateAmounts(

            application.ApprovedAmount,

            application.ActualAmountPaid,

            sponsorship,

            receipt,

            bankStatement,

            findings,
            currentDocuments.Any(x => x.DocumentType == TniDocumentType.BankStatement &&
                x.VerificationStatus == DocumentVerificationStatus.Verified),
            currentDocuments.Any(x => x.DocumentType == TniDocumentType.ExamPaymentReceipt &&
                x.VerificationStatus == DocumentVerificationStatus.Verified));

        // Successful completion evidence.

        var completionDate =

            certificate?.ExamDate ??

            certificate?.IssueDate ??

            application.ExamDate;

        var successfulCompletion =

            certificate is not null &&

            IsSuccessfulResult(certificate.Result) &&

            IsSuccessfulResult(application.Result);

        if (certificate is not null && !successfulCompletion)

        {

            AddFinding(

                findings,

                "CERTIFICATE_RESULT_NOT_CONFIRMED",

                "Certification completion",

                "The certificate result does not establish successful completion.",

                AssessmentFindingSeverity.RequiresReview,

                documentIds.GetValueOrDefault(

                    TniDocumentType.ExamCertificate));

        }

        // POC scope: YASH India.

        // Permanent employment is established by the issued sponsorship letter.

        var hasSponsorship = sponsorship is not null;

        var policyRequest = new PolicyEvaluationRequest

        {

            EmployeeCountry = "India",

            EmploymentRegion = hasSponsorship

                ? EmploymentRegion.YashIndia

                : EmploymentRegion.Unknown,

            IsPermanentEmployee = hasSponsorship,

            IsSuccessfullyCompleted = successfulCompletion,

            CompletionDate = completionDate,

            ClaimSubmissionDate = application.CreatedAt,

            HasCertificateOrMarksheet = certificate is not null,

            HasInvoiceReceiptOrPaymentProof =

                receipt is not null || bankStatement is not null,

            // Existing POC mapping retained.

            // Confirm that the sponsorship letter satisfies

            // the approved L&D email evidence requirement.

            HasApprovedLAndDEmail = sponsorship is not null,

            TotalTrainingCostIncludingTaxes =

                application.ActualAmountPaid > 0

                    ? application.ActualAmountPaid

                    : application.ApprovedAmount,

            IsGroupTraining = false

        };

        var policyResult = _policyEvaluator.Evaluate(policyRequest);

        foreach (var policyFinding in policyResult.Findings)

        {

            findings.Add(new AssessmentFinding(

                policyFinding.Code,

                policyFinding.Rule,

                policyFinding.Message,

                (AssessmentFindingSeverity)(int)policyFinding.Severity));

        }

        var requiresManualReview =

            policyResult.RequiresManualReview ||

            findings.Any(x =>

                x.Severity == AssessmentFindingSeverity.RequiresReview);

        var hasNonCompliance =

            findings.Any(x =>

                x.Severity == AssessmentFindingSeverity.NonCompliance);

        // Any adverse finding (warning, manual-review or non-compliance)
        // makes a full payable recommendation unsafe. HR must resolve or
        // explicitly override the finding before deciding an amount.
        var hasAdverseFinding = findings.Any(x =>
            x.Severity != AssessmentFindingSeverity.Information);
        var documentsMissing = requiredTypes.Count(
            x => !normalizedDocuments.ContainsKey(x));
        var isWithinPolicy = policyResult.IsWithinPolicy &&
            !hasNonCompliance && !hasAdverseFinding &&
            !requiresManualReview && documentsMissing == 0;
        decimal? recommendedPayableAmount = isWithinPolicy
            ? Math.Min(application.ApprovedAmount, application.ActualAmountPaid)
            : null;
        if (recommendedPayableAmount is <= 0) recommendedPayableAmount = null;

        var result = new ApplicationAssessmentResult

        {

            ApplicationId = application.Id,

            ApplicationNumber = application.ApplicationNumber,

            EmployeeId = application.EmployeeId,

            CertificationName = application.CertificationName,

            DocumentsAnalyzed = normalizedDocuments.Count,

            DocumentsMissing = documentsMissing,

            RequiresManualReview = requiresManualReview,

            IsWithinPolicy = isWithinPolicy,

            RecommendedPayableAmount = recommendedPayableAmount,

            PolicyEvaluation = policyResult,

            Findings = findings

        };

        var snapshot = TniApplicationAssessment.Create(

            application.Id,

            JsonSerializer.Serialize(result, JsonOptions),

            JsonSerializer.Serialize(

                extractionReferences

                    .OrderBy(

                        x => x.DocumentType,

                        StringComparer.Ordinal)

                    .ThenBy(x => x.DocumentId),

                JsonOptions),

            evidenceFingerprint,

            PolicyVersion);

        // Saves the snapshot or retrieves the matching snapshot

        // if another concurrent request inserted it first.

        var savedSnapshot =

            await _assessmentRepository.AddOrGetExistingAsync(

                snapshot,

                cancellationToken);

        if (savedSnapshot is null)

        {

            throw new InvalidOperationException(

                "The assessment snapshot could not be saved or retrieved.");

        }

        await _publisher.Publish(
            new AssessmentCompletedNotification(savedSnapshot.Id, applicationId, actorRole, correlationId),
            cancellationToken);

        var saved = DeserializeAssessment(savedSnapshot.AssessmentJson);
        saved.AssessmentId = savedSnapshot.Id;
        return saved;

    }

    private static ApplicationAssessmentResult DeserializeAssessment(

        string assessmentJson)

    {

        var result =

            JsonSerializer.Deserialize<ApplicationAssessmentResult>(

                assessmentJson,

                JsonOptions);

        return result ?? throw new InvalidOperationException(

            "The saved assessment snapshot could not be deserialized.");

    }

    private static string CreateEvidenceFingerprint(

        TniApplication application,

        string authenticatedEmployeeId,

        IReadOnlyCollection<AssessmentExtractionReference> references)

    {

        var payload = new

        {

            PolicyVersion,

            Application = new

            {

                application.Id,

                application.EmployeeId,

                AuthenticatedEmployeeId = authenticatedEmployeeId,

                application.CertificationName,

                application.ExamCode,

                application.ApprovedAmount,

                application.ActualAmountPaid,

                application.ExamDate,

                application.CreatedAt

            },

            Extractions = references

                .OrderBy(

                    x => x.DocumentType,

                    StringComparer.Ordinal)

                .ThenBy(x => x.DocumentId)

                .Select(x => new

                {

                    x.DocumentType,

                    x.DocumentId,

                    x.ExtractionId,

                    x.NormalizedExtractionId,

                    x.VersionNumber,

                    x.VerificationStatus,

                    x.VerificationNotes

                })

                .ToArray()

        };

        var json = JsonSerializer.Serialize(payload, JsonOptions);

        var bytes = Encoding.UTF8.GetBytes(json);

        var hash = SHA256.HashData(bytes);

        return Convert.ToHexString(hash);

    }

    private static NormalizedDocumentData? GetDocument(

        Dictionary<TniDocumentType, NormalizedDocumentData> documents,

        TniDocumentType documentType)

    {

        return documents.TryGetValue(documentType, out var data)

            ? data

            : null;

    }


    private static int EvidenceScore(NormalizedDocumentData data, double? confidence)
    {
        var score = (int)Math.Round((confidence ?? 0) * 100);
        score += data.BankTransactions.Count(x => x.TransactionAmount.HasValue) * 25;
        score += data.BankTransactions.Count(x => x.TransactionDate.HasValue) * 10;
        if (data.TransactionAmount.HasValue) score += 25;
        if (data.TransactionDate.HasValue) score += 10;
        if (data.ApprovedAmount.HasValue) score += 20;
        if (!string.IsNullOrWhiteSpace(data.EmployeeId)) score += 10;
        if (!string.IsNullOrWhiteSpace(data.CandidateName)) score += 10;
        if (!string.IsNullOrWhiteSpace(data.AccountHolderName)) score += 10;
        if (!string.IsNullOrWhiteSpace(data.CertificationName)) score += 10;
        if (!string.IsNullOrWhiteSpace(data.ExamCode)) score += 10;
        if (!string.IsNullOrWhiteSpace(data.Result)) score += 10;
        score -= data.MissingFields.Count * 5;
        return score;
    }

    private static void ValidateEmployeeIdentity(

        string currentEmployeeId,

        string applicationEmployeeId,

        Dictionary<TniDocumentType, NormalizedDocumentData> documents,

        List<AssessmentFinding> findings)

    {

        if (!string.Equals(

            currentEmployeeId,

            applicationEmployeeId,

            StringComparison.OrdinalIgnoreCase))

        {

            AddFinding(

                findings,

                "APPLICATION_EMPLOYEE_ID_MISMATCH",

                "Employee identity",

                "The application employee ID does not match the authenticated employee.",

                AssessmentFindingSeverity.NonCompliance);

        }

        foreach (var item in documents)

        {

            var extractedId = item.Value.EmployeeId;

            if (string.IsNullOrWhiteSpace(extractedId))

            {

                continue;

            }

            if (!string.Equals(

                extractedId.Trim(),

                applicationEmployeeId.Trim(),

                StringComparison.OrdinalIgnoreCase))

            {

                AddFinding(

                    findings,

                    "DOCUMENT_EMPLOYEE_ID_MISMATCH",

                    "Employee identity",

                    $"{item.Key} contains an employee ID that differs from the application.",

                    AssessmentFindingSeverity.RequiresReview);

            }

        }

    }

    private static void ValidateCertification(

        string applicationCertification,

        string applicationExamCode,

        Dictionary<TniDocumentType, NormalizedDocumentData> documents,

        List<AssessmentFinding> findings)

    {

        foreach (var item in documents)

        {

            var extractedCertification = item.Value.CertificationName;

            var extractedExamCode = item.Value.ExamCode;

            var hasApplicationCode =

                !string.IsNullOrWhiteSpace(applicationExamCode);

            var hasDocumentCode =

                !string.IsNullOrWhiteSpace(extractedExamCode);

            // Exam codes are stronger identifiers than title variations.

            if (hasApplicationCode && hasDocumentCode)

            {

                if (!string.Equals(

                    NormalizeExamCode(applicationExamCode),

                    NormalizeExamCode(extractedExamCode!),

                    StringComparison.OrdinalIgnoreCase))

                {

                    AddFinding(

                        findings,

                        "EXAM_CODE_MISMATCH",

                        "Certification matching",

                        $"{item.Key} contains an exam code that differs from the application.",

                        AssessmentFindingSeverity.RequiresReview);

                }

                // Do not additionally report a title mismatch when

                // the document has an exam code.

                continue;

            }

            if (!string.IsNullOrWhiteSpace(extractedCertification) &&

                !AreCertificationNamesEquivalent(

                    applicationCertification,

                    extractedCertification,

                    applicationExamCode))

            {

                AddFinding(

                    findings,

                    "CERTIFICATION_NAME_MISMATCH",

                    "Certification matching",

                    $"{item.Key} contains a certification name that differs from the application.",

                    AssessmentFindingSeverity.RequiresReview);

            }

        }

    }

    private static bool AreCertificationNamesEquivalent(

        string applicationCertification,

        string documentCertification,

        string? examCode)

    {

        var applicationName = NormalizeCertificationName(

            applicationCertification,

            examCode);

        var documentName = NormalizeCertificationName(

            documentCertification,

            examCode);

        if (string.IsNullOrWhiteSpace(applicationName) ||

            string.IsNullOrWhiteSpace(documentName))

        {

            return false;

        }

        if (string.Equals(

            applicationName,

            documentName,

            StringComparison.OrdinalIgnoreCase))

        {

            return true;

        }

        return applicationName.Contains(

                   documentName,

                   StringComparison.OrdinalIgnoreCase) ||

               documentName.Contains(

                   applicationName,

                   StringComparison.OrdinalIgnoreCase);

    }

    private static string NormalizeCertificationName(

        string value,

        string? examCode)

    {

        var normalized = value.Trim();

        if (!string.IsNullOrWhiteSpace(examCode))

        {

            normalized = Regex.Replace(

                normalized,

                Regex.Escape(examCode.Trim()),

                " ",

                RegexOptions.IgnoreCase);

        }

        normalized = Regex.Replace(

            normalized,

            @"\bMicrosoft\s+Certified\b",

            " ",

            RegexOptions.IgnoreCase);

        normalized = Regex.Replace(

            normalized,

            @"\b(certification|certificate|expert)\b",

            " ",

            RegexOptions.IgnoreCase);

        normalized = Regex.Replace(

            normalized,

            @"[^\p{L}\p{N}]+",

            " ");

        return string.Join(

            " ",

            normalized.Split(

                ' ',

                StringSplitOptions.RemoveEmptyEntries |

                StringSplitOptions.TrimEntries));

    }

    private static string NormalizeExamCode(string value)

    {

        return Regex.Replace(

            value.Trim(),

            @"[\s\-]+",

            string.Empty).ToUpperInvariant();

    }

    private static void ValidateAmounts(

        decimal approvedAmount,

        decimal actualAmountPaid,

        NormalizedDocumentData? sponsorship,

        NormalizedDocumentData? receipt,

        NormalizedDocumentData? bankStatement,

        List<AssessmentFinding> findings,
        bool bankManuallyVerified = false,
        bool receiptManuallyVerified = false)

    {

        if (sponsorship?.ApprovedAmount is decimal extractedApproved &&

            extractedApproved != approvedAmount)

        {

            AddFinding(

                findings,

                "SPONSORSHIP_AMOUNT_MISMATCH",

                "Financial verification",

                "The sponsorship letter amount differs from the application amount.",

                AssessmentFindingSeverity.RequiresReview);

        }

        if (receipt?.TransactionAmount is decimal receiptAmount &&

            actualAmountPaid > 0 &&

            receiptAmount != actualAmountPaid)

        {

            AddFinding(

                findings,

                "RECEIPT_AMOUNT_MISMATCH",

                "Financial verification",

                "The receipt amount differs from the application payment amount.",

                AssessmentFindingSeverity.RequiresReview);

        }

        if (receipt is null || bankStatement is null ||

            !receipt.TransactionAmount.HasValue)

        {

            return;

        }

        // Prefer the new collection. Fall back to legacy properties

        // for previously stored normalized bank statement records.

        var transactions = bankStatement.BankTransactions.ToList();

        if (transactions.Count == 0 &&

            (bankStatement.TransactionDate.HasValue ||

             bankStatement.TransactionAmount.HasValue))

        {

            transactions.Add(new NormalizedBankTransaction

            {

                TransactionDate = bankStatement.TransactionDate,

                TransactionAmount = bankStatement.TransactionAmount,

                TransactionDirection = bankStatement.TransactionDirection,

                TransactionReference = bankStatement.TransactionReference,

                TransactionDescription = bankStatement.TransactionDescription,

                Currency = bankStatement.Currency

            });

        }

        var debitTransactions = transactions

            .Where(IsDebitTransaction)

            .ToList();

        if (debitTransactions.Count == 0)

        {

            AddFinding(

                findings,

                "BANK_DEBIT_TRANSACTION_NOT_FOUND",

                "Financial verification",

                "No debit transaction could be identified in the bank statement.",

                bankManuallyVerified && receiptManuallyVerified ? AssessmentFindingSeverity.Information : AssessmentFindingSeverity.RequiresReview);

            return;

        }

        var receiptAmountToMatch = Math.Abs(receipt.TransactionAmount.Value);

        var amountMatches = debitTransactions

            .Where(x => x.TransactionAmount.HasValue &&

                        Math.Abs(x.TransactionAmount.Value) == receiptAmountToMatch)

            .ToList();

        if (amountMatches.Count == 0)

        {

            AddFinding(

                findings,

                "BANK_TRANSACTION_AMOUNT_MISMATCH",

                "Financial verification",

                "No debit transaction matching the receipt amount was found in the bank statement.",

                bankManuallyVerified && receiptManuallyVerified ? AssessmentFindingSeverity.Information : AssessmentFindingSeverity.RequiresReview);

            return;

        }

        // Compare the actual transaction date, never statement generation date.

        if (!receipt.TransactionDate.HasValue)

        {

            AddFinding(

                findings,

                "BANK_TRANSACTION_MATCH_REQUIRES_REVIEW",

                "Financial verification",

                "The receipt does not contain a transaction date for reliable bank reconciliation.",

                bankManuallyVerified && receiptManuallyVerified ? AssessmentFindingSeverity.Information : AssessmentFindingSeverity.RequiresReview);

            return;

        }

        var receiptDate = receipt.TransactionDate.Value.Date;

        var dateMatches = amountMatches

            .Where(x => x.TransactionDate.HasValue &&

                        Math.Abs(

                            (x.TransactionDate.Value.Date - receiptDate).TotalDays) <= 1)

            .ToList();

        if (dateMatches.Count == 0)

        {

            AddFinding(

                findings,

                "BANK_TRANSACTION_DATE_REQUIRES_REVIEW",

                "Financial verification",

                "A debit matching the receipt amount exists, but its transaction date differs by more than one day. The statement generation date is not used for this comparison.",

                bankManuallyVerified && receiptManuallyVerified ? AssessmentFindingSeverity.Information : AssessmentFindingSeverity.RequiresReview);

            return;

        }

        if (dateMatches.Count > 1)

        {

            AddFinding(

                findings,

                "BANK_TRANSACTION_MATCH_AMBIGUOUS",

                "Financial verification",

                "Multiple bank debit transactions match the receipt amount and date range. Manual identification is required.",

                bankManuallyVerified && receiptManuallyVerified ? AssessmentFindingSeverity.Information : AssessmentFindingSeverity.RequiresReview);

            return;

        }

        var matched = dateMatches[0];

        AddFinding(

            findings,

            "BANK_TRANSACTION_AMOUNT_MATCHED",

            "Financial verification",

            $"The receipt amount of {receiptAmountToMatch:F2} matches a bank debit transaction. Receipt date: {receiptDate:dd MMM yyyy}; bank transaction date: {matched.TransactionDate:dd MMM yyyy}. Statement generation date is not treated as the transaction date.",

            AssessmentFindingSeverity.Information);

    }

    private static bool IsDebitTransaction(

        NormalizedBankTransaction transaction)

    {

        if (transaction.TransactionAmount is decimal amount && amount < 0)

        {

            return true;

        }

        if (!string.IsNullOrWhiteSpace(transaction.TransactionDirection))

        {

            if (transaction.TransactionDirection.Contains(

                "debit",

                StringComparison.OrdinalIgnoreCase))

            {

                return true;

            }

            if (transaction.TransactionDirection.Contains(

                "credit",

                StringComparison.OrdinalIgnoreCase))

            {

                return false;

            }

        }

        return false;

    }

    private static bool IsSuccessfulResult(string? result)

    {

        if (string.IsNullOrWhiteSpace(result))

        {

            return false;

        }

        var normalized = result.Trim().ToLowerInvariant();
        if (normalized.Contains("not pass") || normalized.Contains("fail") ||
            normalized.Contains("unsuccess") || normalized.Contains("not completed") ||
            normalized.Contains("incomplete"))
            return false;
        return normalized.Contains("pass") || normalized.Contains("success") ||
               normalized.Contains("completed");

    }

    private static string DocumentTypeName(TniDocumentType type) => type switch
    {
        TniDocumentType.SponsorshipApprovalLetter => "Sponsorship approval letter",
        TniDocumentType.BankStatement => "Bank statement",
        TniDocumentType.ExamPaymentReceipt => "Exam payment receipt",
        TniDocumentType.ExamCertificate => "Exam certificate",
        _ => "Document"
    };

    private static void AddFinding(

        List<AssessmentFinding> findings,

        string code,

        string category,

        string message,

        AssessmentFindingSeverity severity,

        Guid? documentId = null)

    {

        findings.Add(new AssessmentFinding(

            code,

            category,

            message,

            severity,

            documentId));

    }

    private sealed record AssessmentExtractionReference

    {

        public string DocumentType { get; init; } = string.Empty;

        public Guid DocumentId { get; init; }

        public Guid? ExtractionId { get; init; }

        public Guid? NormalizedExtractionId { get; init; }

        public int VersionNumber { get; init; }

        public string VerificationStatus { get; init; } = string.Empty;

        public string? VerificationNotes { get; init; }

    }

}
