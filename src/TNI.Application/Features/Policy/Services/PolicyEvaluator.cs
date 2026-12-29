using TNI.Application.Abstractions.Policy;

using TNI.Application.Features.Policy.Models;

namespace TNI.Application.Features.Policy.Services;

public sealed class PolicyEvaluator : IPolicyEvaluator

{

    private const int ClaimSubmissionWindowDays = 90;

    public Task<PolicyEvaluationResult> EvaluateAsync(

        PolicyEvaluationRequest request,

        CancellationToken cancellationToken = default)

    {

        cancellationToken.ThrowIfCancellationRequested();

        return Task.FromResult(Evaluate(request));

    }

    public PolicyEvaluationResult Evaluate(

        PolicyEvaluationRequest request)

    {

        ArgumentNullException.ThrowIfNull(request);

        var findings = new List<PolicyFinding>();

        decimal? individualCost = null;

        int? retentionPeriodMonths = null;

        string? retentionDecision = null;

        var requiresManualReview = false;

        // 1. Employee policy scope.

        var isWithinScope = EvaluateEmployeeScope(

            request,

            findings,

            ref requiresManualReview);

        if (!isWithinScope)

        {

            return BuildResult(

                false,

                requiresManualReview,

                null,

                null,

                null,

                findings);

        }

        // 2. Sponsorship approval is an upstream process.

        // The issued sponsorship letter is treated as confirmation

        // that sponsorship prerequisites were completed.

        // Business justification, TNA, BUH approval and prior

        // approval dates are not reassessed during reimbursement.

        // 3. Successful certification completion.

        if (!request.IsSuccessfullyCompleted)

        {

            AddFinding(

                findings,

                "CERTIFICATION_NOT_COMPLETED",

                "Successful completion",

                "The policy provides reimbursement after successful " +

                "completion of certification and/or training. " +

                "Claim eligibility cannot yet be confirmed.",

                PolicyFindingSeverity.RequiresReview);

            requiresManualReview = true;

        }

        else

        {

            EvaluateClaimSubmission(

                request,

                findings,

                ref requiresManualReview);

            EvaluateRequiredEvidence(

                request,

                findings);

        }

        // 4. Recovery and retention calculations.

        if (request.EmploymentRegion == EmploymentRegion.YashIndia &&

            request.IsPermanentEmployee)

        {

            individualCost = CalculateIndividualCost(

                request,

                findings,

                ref requiresManualReview);

            if (individualCost.HasValue)

            {

                EvaluateRetention(

                    individualCost.Value,

                    findings,

                    ref requiresManualReview,

                    out retentionPeriodMonths,

                    out retentionDecision);

            }

        }

        else

        {

            AddFinding(

                findings,

                "RECOVERY_RULE_NOT_APPLICABLE",

                "Recovery and retention",

                "Section 4.2 recovery requirements apply only to " +

                "permanent employees of YASH India. No retention " +

                "period has been calculated for this employee.",

                PolicyFindingSeverity.Information);

        }

        var hasNonCompliance = findings.Any(

            x => x.Severity == PolicyFindingSeverity.NonCompliance);

        return BuildResult(

            !hasNonCompliance,

            requiresManualReview,

            individualCost,

            retentionPeriodMonths,

            retentionDecision,

            findings);

    }

    private static bool EvaluateEmployeeScope(

        PolicyEvaluationRequest request,

        List<PolicyFinding> findings,

        ref bool requiresManualReview)

    {

        if (request.EmploymentRegion == EmploymentRegion.YashEurope)

        {

            AddFinding(

                findings,

                "EUROPE_POLICY_SCOPE",

                "Employee eligibility",

                "The policy applies to all employees of YASH Europe.",

                PolicyFindingSeverity.Information);

            return true;

        }

        if (request.EmploymentRegion == EmploymentRegion.YashIndia)

        {

            if (!request.IsPermanentEmployee)

            {

                AddFinding(

                    findings,

                    "INDIA_EMPLOYEE_OUTSIDE_SCOPE",

                    "Employee eligibility",

                    "The policy scope specifies permanent employees " +

                    "of YASH India. This employee's eligibility " +

                    "requires confirmation.",

                    PolicyFindingSeverity.RequiresReview);

                requiresManualReview = true;

                return false;

            }

            return true;

        }

        AddFinding(

            findings,

            "EMPLOYMENT_REGION_UNKNOWN",

            "Employee eligibility",

            "The employee's YASH employment region is missing or " +

            "unknown. Confirm whether the employee belongs to " +

            "YASH India or YASH Europe.",

            PolicyFindingSeverity.RequiresReview);

        requiresManualReview = true;

        return false;

    }

    private static void EvaluateClaimSubmission(

        PolicyEvaluationRequest request,

        List<PolicyFinding> findings,

        ref bool requiresManualReview)

    {

        if (!request.CompletionDate.HasValue)

        {

            AddFinding(

                findings,

                "COMPLETION_DATE_MISSING",

                "Claim submission deadline",

                "The completion date is required to evaluate " +

                "the 90-day claim submission window.",

                PolicyFindingSeverity.RequiresReview);

            requiresManualReview = true;

            return;

        }

        if (!request.ClaimSubmissionDate.HasValue)

        {

            AddFinding(

                findings,

                "CLAIM_SUBMISSION_DATE_MISSING",

                "Claim submission deadline",

                "The claim submission date has not been provided.",

                PolicyFindingSeverity.RequiresReview);

            requiresManualReview = true;

            return;

        }

        var completionDate = request.CompletionDate.Value.Date;

        var submissionDate = request.ClaimSubmissionDate.Value.Date;

        if (submissionDate < completionDate)

        {

            AddFinding(

                findings,

                "CLAIM_DATE_BEFORE_COMPLETION",

                "Claim submission deadline",

                "The claim submission date is earlier than the " +

                "recorded completion date. Verify both dates.",

                PolicyFindingSeverity.RequiresReview);

            requiresManualReview = true;

            return;

        }

        var elapsedDays = (submissionDate - completionDate).Days;

        if (elapsedDays > ClaimSubmissionWindowDays)

        {

            AddFinding(

                findings,

                "CLAIM_SUBMITTED_AFTER_90_DAYS",

                "Claim submission deadline",

                $"The claim was submitted {elapsedDays} days after " +

                "completion. The policy requires submission within " +

                "90 days.",

                PolicyFindingSeverity.NonCompliance);

        }

        else

        {

            AddFinding(

                findings,

                "CLAIM_SUBMITTED_WITHIN_90_DAYS",

                "Claim submission deadline",

                $"The claim was submitted {elapsedDays} days after " +

                "completion, within the 90-day submission window.",

                PolicyFindingSeverity.Information);

        }

    }

    private static void EvaluateRequiredEvidence(

        PolicyEvaluationRequest request,

        List<PolicyFinding> findings)

    {

        AddRequiredEvidence(

            request.HasCertificateOrMarksheet,

            "CERTIFICATE_OR_MARKSHEET_MISSING",

            "Soft copy of certificate or marksheet",

            findings);

        AddRequiredEvidence(

            request.HasInvoiceReceiptOrPaymentProof,

            "PAYMENT_EVIDENCE_MISSING",

            "Soft copy of invoice/receipt or payment proof",

            findings);

        AddRequiredEvidence(

            request.HasApprovedLAndDEmail,

            "APPROVED_LND_EMAIL_MISSING",

            "Approved email from L&D",

            findings);

    }

    private static void AddRequiredEvidence(

        bool isPresent,

        string code,

        string requirement,

        List<PolicyFinding> findings)

    {

        if (isPresent)

        {

            return;

        }

        AddFinding(

            findings,

            code,

            requirement,

            $"Required claim evidence is missing: {requirement}.",

            PolicyFindingSeverity.NonCompliance);

    }

    private static decimal? CalculateIndividualCost(

        PolicyEvaluationRequest request,

        List<PolicyFinding> findings,

        ref bool requiresManualReview)

    {

        var totalCost = request.TotalTrainingCostIncludingTaxes;

        if (!totalCost.HasValue || totalCost.Value <= 0)

        {

            AddFinding(

                findings,

                "INVALID_TRAINING_COST",

                "Training cost",

                "A positive total training cost including taxes " +

                "is required to calculate the retention period.",

                PolicyFindingSeverity.RequiresReview);

            requiresManualReview = true;

            return null;

        }

        if (!request.IsGroupTraining)

        {

            return totalCost.Value;

        }

        if (!request.ParticipantCount.HasValue ||

            request.ParticipantCount.Value <= 0)

        {

            AddFinding(

                findings,

                "INVALID_GROUP_PARTICIPANT_COUNT",

                "Group training cost",

                "A valid participant count is required to calculate " +

                "the individual training cost.",

                PolicyFindingSeverity.RequiresReview);

            requiresManualReview = true;

            return null;

        }

        var individualCost =

            totalCost.Value / request.ParticipantCount.Value;

        AddFinding(

            findings,

            "GROUP_INDIVIDUAL_COST_CALCULATED",

            "Group training cost",

            $"Individual training cost calculated as {totalCost.Value:N2} " +

            "divided by " + request.ParticipantCount.Value +

            $" participants = {individualCost:N2}.",

            PolicyFindingSeverity.Information);

        return individualCost;

    }

    private static void EvaluateRetention(

        decimal individualCost,

        List<PolicyFinding> findings,

        ref bool requiresManualReview,

        out int? retentionPeriodMonths,

        out string? retentionDecision)

    {

        retentionPeriodMonths = null;

        retentionDecision = null;

        if (individualCost <= 25000m)

        {

            retentionPeriodMonths = 6;

        }

        else if (individualCost >= 25001m &&

                 individualCost <= 125000m)

        {

            retentionPeriodMonths = 12;

        }

        else if (individualCost >= 125001m &&

                 individualCost <= 225000m)

        {

            retentionPeriodMonths = 18;

        }

        else if (individualCost >= 225001m &&

                 individualCost <= 300000m)

        {

            retentionPeriodMonths = 24;

        }

        else if (individualCost >= 300001m)

        {

            retentionDecision =

                "Head L&D and BUH/BGH decision required. " +

                "Maximum retention period: 36 months.";

            requiresManualReview = true;

            AddFinding(

                findings,

                "MANAGEMENT_RETENTION_DECISION_REQUIRED",

                "Retention period",

                "For individual cost of INR 300,001 or more, " +

                "Head L&D and BUH/BGH must decide the retention " +

                "period, with a maximum of 3 years.",

                PolicyFindingSeverity.RequiresReview);

            return;

        }

        else

        {

            requiresManualReview = true;

            AddFinding(

                findings,

                "RETENTION_COST_BAND_UNDEFINED",

                "Retention period",

                $"Individual cost INR {individualCost:N2} falls " +

                "between the explicitly stated policy cost bands. " +

                "Manual L&D clarification is required.",

                PolicyFindingSeverity.RequiresReview);

            return;

        }

        AddFinding(

            findings,

            "RETENTION_PERIOD_CALCULATED",

            "Retention period",

            $"Individual cost INR {individualCost:N2} falls within " +

            "the applicable policy band. Retention period: " +

            $"{retentionPeriodMonths} months.",

            PolicyFindingSeverity.Information);

    }

    private static PolicyEvaluationResult BuildResult(

        bool isWithinPolicy,

        bool requiresManualReview,

        decimal? individualCost,

        int? retentionPeriodMonths,

        string? retentionDecision,

        List<PolicyFinding> findings)

    {

        return new PolicyEvaluationResult

        {

            IsWithinPolicy = isWithinPolicy,

            RequiresManualReview = requiresManualReview,

            IndividualCost = individualCost,

            RetentionPeriodMonths = retentionPeriodMonths,

            RetentionDecision = retentionDecision,

            Findings = findings

        };

    }

    private static void AddFinding(

        List<PolicyFinding> findings,

        string code,

        string rule,

        string message,

        PolicyFindingSeverity severity)

    {

        findings.Add(new PolicyFinding

        {

            Code = code,

            Rule = rule,

            Message = message,

            Severity = severity

        });

    }

}
