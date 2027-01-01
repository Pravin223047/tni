namespace TNI.Application.Tests;

// Regression guard: valid claim Next must never look silently dead.
// Standard Blazor binding is the only source of truth: no DOM read,
// no awaited duplicate lookup, and every click gives feedback.
public sealed class ClaimNextRegressionTests
{
    [Fact]
    public void ClaimStepCheckUsesBoundModelAndAlwaysGivesFeedback()
    {
        var root = FindRepositoryRoot();
        var page = File.ReadAllText(Path.Combine(root,
            "src", "TNI.Blazor", "Components", "Pages", "NewApplication.razor"));
        Assert.DoesNotContain("CommitDomFieldValuesAsync", page);
        Assert.DoesNotContain("tniNavigation.inputValues", page);
        Assert.DoesNotContain("await LoadExistingClaimsAsync()", page.Split("private Task HandleStepSubmitAsync()")[1].Split("private bool ValidateCurrentStep()")[0]);
        Assert.DoesNotContain("mb-24", page);
        Assert.Contains("Toasts.ValidationItems(_validationProblems)", page);
        Assert.Contains("Claim details accepted", page);
        Assert.Contains("value=\"@Application.CertificationName\"", page);
        Assert.Contains("value=\"@Application.Category\"", page);
        // Rapid typing: fields are uncontrolled while typing and commit
        // on change via a plain ChangeEventArgs handler; no oninput
        // rerender can overwrite newer DOM text, and change fires before
        // the Next click so first-click validation still works.
        Assert.Contains("OnClaimTextChanged(nameof(TniApplicationModel.CertificationName)", page);
        Assert.Contains("OnClaimNumberChanged(nameof(TniApplicationModel.ApprovedAmount)", page);
        Assert.DoesNotContain("@oninput", page);
        Assert.DoesNotContain("ScheduleTypingValidationRefresh", page);
        // Step 4: native "No file chosen" label is hidden; custom
        // Choose/Change file label plus selected-file status is shown.
        Assert.Contains("Choose file", page);
        Assert.Contains("Change file", page);
        Assert.Contains("class=\"sr-only\"", page);
        Assert.DoesNotContain(":event=\"on", page);
        // Navigation to claim must not wait for dashboard/layout API init.
        var layout = File.ReadAllText(Path.Combine(root,
            "src", "TNI.Blazor", "Components", "Layout", "DashboardLayout.razor"));
        var dashboard = File.ReadAllText(Path.Combine(root,
            "src", "TNI.Blazor", "Components", "Pages", "Dashboard.razor"));
        Assert.DoesNotContain("override async Task OnInitializedAsync", layout);
        Assert.DoesNotContain("override Task OnInitializedAsync", dashboard);
        Assert.Contains("LoadGlobalApplicationsAsync", layout);
        // First Claim click must show loading immediately, never leave the
        // dashboard visible with no feedback while the form mounts.
        var routes = File.ReadAllText(Path.Combine(root,
            "src", "TNI.Blazor", "Components", "Routes.razor"));
        Assert.Contains("OnNavigateAsync=\"HandleNavigateAsync\"", routes);
        Assert.Contains("<Navigating>", routes);
        Assert.Contains("Opening Claim Reimbursement", routes);
        var navigationJs = File.ReadAllText(Path.Combine(root,
            "src", "TNI.Blazor", "wwwroot", "tni-navigation.js"));
        Assert.Contains("tni-claim-opening", navigationJs);
        Assert.Contains("prefetchClaim", navigationJs);
    }

    [Fact]
    public void DuplicateAndValidationMessagesNameActualFields()
    {
        var root = FindRepositoryRoot();
        var page = File.ReadAllText(Path.Combine(root,
            "src", "TNI.Blazor", "Components", "Pages", "NewApplication.razor"));
        Assert.DoesNotContain("Duplicate check will run again", page);
        Assert.Contains("DuplicateMatchedFields", page);
        Assert.Contains("Application ID:", page);
        Assert.Contains("Status:", page);
        Assert.Contains("BuildValidationProblems", page);
        Assert.Contains("list-decimal space-y-1.5", page);
        var toasts = File.ReadAllText(Path.Combine(root,
            "src", "TNI.Blazor", "Components", "Shared", "TniToasts.razor"));
        Assert.Contains("toast.Items", toasts);
        Assert.Contains("list-decimal space-y-1.5", toasts);
        Assert.Contains("Certification Name", page);
        Assert.Contains("Exam Name / Code", page);
    }

    [Fact]
    public void NoComponentBindingUsesDomEventModifierThatCrashesCircuit()
    {
        // @bind-Value:event="oninput" on InputText generates an unmatched
        // DOM oninput EventCallback<string>; the browser sends
        // ChangeEventArgs, crashing the circuit on first keystroke and
        // killing Next, toast, calendar and Saarthi together.
        var root = FindRepositoryRoot();
        var components = Path.Combine(root, "src", "TNI.Blazor", "Components");
        foreach (var file in Directory.EnumerateFiles(components, "*.razor", SearchOption.AllDirectories))
        {
            var text = File.ReadAllText(file);
            Assert.DoesNotContain(":event=\"on", text);
        }
    }

    [Fact]
    public void ClaimRecoveryTypingAndTimelineRegressionsAreGuarded()
    {
        var root = FindRepositoryRoot();
        var page = File.ReadAllText(Path.Combine(root,
            "src", "TNI.Blazor", "Components", "Pages", "NewApplication.razor"));
        Assert.Contains("OnClaimNumberChanged", page);
        Assert.Contains("RefreshDocumentValidation", page);
        var workspace = File.ReadAllText(Path.Combine(root,
            "src", "TNI.Blazor", "Components", "Pages", "ApplicationWorkspace.razor"));
        Assert.Contains("await RunAutomaticWorkflowAsync(CancellationToken.None)", workspace);
        Assert.Contains("Processing @_reviewStatus.ProcessingPercent% complete", workspace);
        Assert.Contains("continues in the background if you change page or close this page", workspace);
        Assert.Contains("Mail Sent", workspace);
        Assert.Contains("Resend email", File.ReadAllText(Path.Combine(root,
            "src", "TNI.Blazor", "Components", "Pages", "HrClaimDetails.razor")));
        Assert.Contains("resend-email", File.ReadAllText(Path.Combine(root,
            "src", "TNI.API", "Controllers", "HrClaimsController.cs")));
        Assert.Contains("[overflow-wrap:anywhere]", workspace);
        Assert.Contains("Mail Sent", File.ReadAllText(Path.Combine(root,
            "src", "TNI.Blazor", "Components", "Applications", "EmailStatusBadge.razor")));
        Assert.Contains("RecipientRejected", File.ReadAllText(Path.Combine(root,
            "src", "TNI.Infrastructure", "Services", "Email", "ReportEmailDeliveryService.cs")));
        // DEMO3: dispatch must be enabled by default, progress must reach
        // 100 only after mail, timeline must read workflow events, and HR
        // resend must be visible before reports exist.
        Assert.Contains("\"Enabled\": true", File.ReadAllText(Path.Combine(root,
            "src", "TNI.API", "appsettings.json")));
        var worker = File.ReadAllText(Path.Combine(root,
            "src", "TNI.Infrastructure", "Reports", "ReportDispatchWorker.cs"));
        Assert.Contains("UpdateProgressByApplicationAsync(job.ApplicationId, 100", worker);
        Assert.Contains("\"MailSent\"", worker);
        Assert.Contains("GetTimelineAsync", workspace);
        Assert.Contains("PDF report and mail are queued", File.ReadAllText(Path.Combine(root,
            "src", "TNI.Blazor", "Components", "Pages", "HrClaimDetails.razor")));
        // One Refresh click must be enough: polling must not break on the
        // HR-waiting stage before the worker sends the HR-verification
        // email, and the timeline must show its Mail Sent entry (event or
        // sent-timestamp fallback) without a second click.
        Assert.Contains("waitingEmailPolls", workspace);
        Assert.Contains("HrVerificationEmailStatus is \"Sent\" or \"NotRequired\"", workspace);
        Assert.Contains("HrVerificationEmailSentAtUtc", workspace);
        Assert.Contains("HR verification required — Mail Sent", workspace);
        Assert.Contains("hrVerificationEmailSentAtUtc", File.ReadAllText(Path.Combine(root,
            "src", "TNI.Application", "Features", "Applications", "Queries",
            "GetEmployeeReviewStatus", "GetEmployeeReviewStatusQueryHandler.cs")));
        Assert.Contains("HrVerificationEmailSentAtUtc", File.ReadAllText(Path.Combine(root,
            "src", "TNI.Application", "Features", "Applications", "Queries",
            "GetEmployeeReviewStatus", "EmployeeReviewStatus.cs")));
        // Console logging must stay in the previous default Microsoft
        // info:/warn: format; Serilog is file-only and the idle mail
        // heartbeat must not flood the terminal again.
        var program = File.ReadAllText(Path.Combine(root,
            "src", "TNI.API", "Program.cs"));
        Assert.Contains("builder.Logging.AddConsole()", program);
        Assert.Contains("builder.Logging.AddDebug()", program);
        Assert.Contains("writeToProviders: true", program);
        Assert.Contains(".WriteTo.File(", program);
        Assert.DoesNotContain(".WriteTo.Console(", program);
        Assert.DoesNotContain("dispatch heartbeat", worker);
        Assert.DoesNotContain("lastHeartbeatUtc", worker);
        // Per-document loading spinner only while verification/analysis
        // is actively running; completed/waiting documents show no rings.
        // HR per-doc unlock, same-file block, finding override, Finance mail.
        Assert.Contains("DocumentProgressSpinner", workspace);
        Assert.Contains("IsDocumentProgressActive(document.ProgressStage)", workspace);
        Assert.DoesNotContain("PercentRing", workspace);
        Assert.Contains("VerificationPercent", workspace);
        Assert.Contains("AnalysisPercent", workspace);
        Assert.Contains("RemainingPercent", workspace);
        var ring = File.ReadAllText(Path.Combine(root, "src", "TNI.Blazor", "Components", "Shared", "DocumentProgressSpinner.razor"));
        Assert.Contains("linearGradient", ring);
        Assert.Contains("animate-spin", ring);
        Assert.Contains("motion-reduce:animate-none", ring);
        Assert.False(File.Exists(Path.Combine(root, "src", "TNI.Blazor", "Components", "Shared", "PercentRing.razor")));
        var hr = File.ReadAllText(Path.Combine(root, "src", "TNI.API", "Controllers", "HrClaimsController.cs"));
        Assert.Contains("unlock-replacement", hr);
        Assert.Contains("assessment/findings/override", hr);
        Assert.Contains("FinanceMail", File.ReadAllText(Path.Combine(root,
            "src", "TNI.Blazor", "Components", "Pages", "HrClaimDetails.razor")));
        Assert.Contains("same file is already uploaded", File.ReadAllText(Path.Combine(root,
            "src", "TNI.Application", "Features", "UploadApplicationDocument", "Commands",
            "UploadApplicationDocumentCommandHandler.cs")));
        var hrDetails = File.ReadAllText(Path.Combine(root, "src", "TNI.Blazor", "Components", "Pages", "HrClaimDetails.razor"));
        Assert.Contains("DocumentProgressSpinner", hrDetails);
        Assert.Contains("IsDocumentProgressActive(document.ProgressStage)", hrDetails);
        Assert.DoesNotContain("PercentRing", hrDetails);
        Assert.Contains("!IsClosed(app.Status) && _details.Application.CanCurrentUserDecide", hrDetails);
        Assert.Contains("Closed claims cannot override assessment findings.", hr);
        Assert.Contains("verificationPercent, analysisPercent, overallPercent", hr);
        Assert.Contains("FinanceMailSent", File.ReadAllText(Path.Combine(root,
            "src", "TNI.Infrastructure", "Services", "Processing", "TniFinalDecisionWorker.cs")));
    }


    [Fact]
    public void ClaimAuditRefreshSafetyAndTimelineRegressionsAreGuarded()
    {
        var root = FindRepositoryRoot();
        var hr = File.ReadAllText(Path.Combine(root, "src", "TNI.API", "Controllers", "HrClaimsController.cs"));
        Assert.Contains("QueueProcessingAfterDocumentChangeAsync", hr);
        Assert.Contains("InformationRequested", hr);
        Assert.Contains("Closed claims cannot change document verification.", hr);
        Assert.Contains("Information findings do not require an HR override.", hr);
        var assessment = File.ReadAllText(Path.Combine(root, "src", "TNI.Application", "Features",
            "Assessment", "Services", "ApplicationAssessmentService.cs"));
        Assert.Contains("hasAdverseFinding", assessment);
        Assert.Contains("RecommendedPayableAmount = recommendedPayableAmount", assessment);
        Assert.Contains("VerificationStatus = document.VerificationStatus.ToString()", assessment);
        var hrDetails = File.ReadAllText(Path.Combine(root, "src", "TNI.Blazor", "Components", "Pages", "HrClaimDetails.razor"));
        Assert.Contains("Not recommended — HR review required", hrDetails);
        // A closed claim's adverse assessment is audit history, not a
        // current instruction that contradicts the final HR decision.
        Assert.Contains("Final decision and assessment history", hrDetails);
        Assert.Contains("historical snapshot recorded before the final decision", hrDetails);
        Assert.Contains("No further HR review or action is required", hrDetails);
        Assert.Contains("Policy eligibility at assessment", hrDetails);
        Assert.Contains("No at assessment — adverse findings were recorded", hrDetails);
        Assert.Contains("Was required at assessment", hrDetails);
        Assert.Contains("Assessment recommendation at that time", hrDetails);
        Assert.Contains("Not recommended at assessment", hrDetails);
        Assert.Contains("Historical assessment findings", hrDetails);
        Assert.Contains("Final HR-approved amount", hrDetails);
        Assert.Contains("No assessment snapshot was recorded before this claim was closed", hrDetails);
        Assert.Contains("!finding.Severity.Equals(\"Information\"", hrDetails);
        Assert.Contains("IsMailDispatchComplete", hrDetails);
        Assert.Contains("Current status:", hrDetails);
        var workspace = File.ReadAllText(Path.Combine(root, "src", "TNI.Blazor", "Components", "Pages", "ApplicationWorkspace.razor"));
        Assert.Contains("AssessmentWithinPolicySafe", workspace);
        Assert.Contains("IsMailComplete", workspace);
        Assert.Contains("DisplayTimeline", workspace);
        Assert.Contains("TimelineStatusMismatch", workspace);
        Assert.Contains("Adverse assessment findings must be resolved or overridden", hr);
        Assert.Contains("Assessment finding was not found in the latest assessment.", hr);
        Assert.Contains("GetApplicationDetailsAsync(ApplicationId, ct)", workspace);
    }

    [Fact]
    public void LiveResidualPayablePendingReplacementAndWordingAreGuarded()
    {
        var root = FindRepositoryRoot();
        var hrDetails = File.ReadAllText(Path.Combine(root, "src", "TNI.Blazor", "Components", "Pages", "HrClaimDetails.razor"));
        // Info-only older snapshot: payable falls back to individual cost.
        Assert.Contains("JsonDecimal(json, \"individualCost\")", hrDetails);
        Assert.Contains("Math.Round(capped, 2", hrDetails);
        Assert.DoesNotContain("idempotency key", hrDetails);
        Assert.DoesNotContain("Mail debug:", hrDetails);
        Assert.DoesNotContain("Error {_details", hrDetails);
        var workspace = File.ReadAllText(Path.Combine(root, "src", "TNI.Blazor", "Components", "Pages", "ApplicationWorkspace.razor"));
        Assert.DoesNotContain("Mail debug:", workspace);
        Assert.Contains("ReportStatusLabel(_reviewStatus.ReportGenerationStatus)", workspace);
        var hr = File.ReadAllText(Path.Combine(root, "src", "TNI.API", "Controllers", "HrClaimsController.cs"));
        Assert.Contains("\"Not started yet\"", hr);
        Assert.DoesNotContain("\"NotStarted\"", hr);
        // Verified pending replacement on undecided claim recovers via
        // backfill/startup and enqueue; decided claims never reopen.
        var repository = File.ReadAllText(Path.Combine(root, "src", "TNI.Infrastructure",
            "Persistence", "Repositories", "TniApplicationRepository.cs"));
        Assert.Contains("TniApplicationStatus.UnderReview", repository);
        Assert.Contains("document.IsPendingReplacement &&", repository);
        var enqueuer = File.ReadAllText(Path.Combine(root, "src", "TNI.Infrastructure",
            "Services", "Submissions", "ApplicationProcessingEnqueuer.cs"));
        Assert.Contains("TniApplicationStatus.Approved or TniApplicationStatus.Rejected", enqueuer);
        Assert.Contains("documents.Any(document => document.IsPendingReplacement)", enqueuer);
        var apiClient = File.ReadAllText(Path.Combine(root, "src", "TNI.Blazor",
            "Services", "Authentication", "AuthenticatedApiClient.cs"));
        Assert.Contains("SafeUserMessage", apiClient);
    }

    [Fact]
    public void EveryMigrationIsDiscoverableByEntityFramework()
    {
        // A migration without [DbContext]/[Migration] attributes (in the
        // migration file or its .Designer.cs partial) is silently skipped
        // by `dotnet ef database update`; queries then fail at runtime
        // with "Invalid column name" (HR claim details, 2026-12-29).
        var root = FindRepositoryRoot();
        var migrationsDirectory = Path.Combine(root, "src", "TNI.Infrastructure",
            "Persistence", "Migrations");
        foreach (var migrationFile in Directory.GetFiles(migrationsDirectory, "*.cs")
                     .Where(file => !file.EndsWith(".Designer.cs", StringComparison.Ordinal)
                         && char.IsDigit(Path.GetFileName(file)[0])))
        {
            var designerFile = migrationFile[..^".cs".Length] + ".Designer.cs";
            var source = File.ReadAllText(migrationFile)
                + (File.Exists(designerFile) ? File.ReadAllText(designerFile) : string.Empty);
            Assert.True(source.Contains("[Migration(\"", StringComparison.Ordinal),
                $"{Path.GetFileName(migrationFile)} has no [Migration] attribute; EF will never apply it.");
            Assert.True(source.Contains("[DbContext(typeof(", StringComparison.Ordinal),
                $"{Path.GetFileName(migrationFile)} has no [DbContext] attribute; EF will never apply it.");
        }
        // Startup must warn visibly when migrations are pending.
        var program = File.ReadAllText(Path.Combine(root, "src", "TNI.API", "Program.cs"));
        Assert.Contains("GetPendingMigrationsAsync", program);
        Assert.Contains("Database migration pending", program);
    }

    [Fact]
    public void GeneralisedClaimEvidenceTimelineAndMailGuardsArePresent()
    {
        var root = FindRepositoryRoot();
        string Read(params string[] parts) => File.ReadAllText(Path.Combine([root, .. parts]));
        var assessment = Read("src", "TNI.Application", "Features", "Assessment", "Services", "ApplicationAssessmentService.cs");
        Assert.Contains("POC-3", assessment);
        Assert.Contains("EvidenceScore", assessment);
        Assert.Contains("GetByDocumentIdAsync", assessment);
        Assert.Contains("Closed or draft claims cannot be reassessed.", assessment);
        Assert.Contains("not pass", assessment);
        var hr = Read("src", "TNI.API", "Controllers", "HrClaimsController.cs");
        Assert.Contains("A document replacement is still pending.", hr);
        Assert.Contains("AssessmentKey={latestAssessment.Id};", hr);
        Assert.Contains("SanitizeTimelineRemarks", hr);
        Assert.Contains("RecommendedPayable(latest.AssessmentJson", hr);
        var processor = Read("src", "TNI.Infrastructure", "Services", "Processing", "ApplicationProcessingJobProcessor.cs");
        Assert.Contains("DocumentReplacementActivated", processor);
        Assert.Contains("Bank statement: HR manual verification is required.", processor.Replace("{DocumentTypeName(x.DocumentType)}", "Bank statement"));
        var dispatch = Read("src", "TNI.Infrastructure", "Reports", "ReportDispatchWorker.cs");
        Assert.Contains("Superseded or closed claim report/mail dispatch skipped.", dispatch);
        Assert.Contains("AssessmentKey={job.AssessmentId}; Employee and HR report mail sent.", dispatch);
        var final = Read("src", "TNI.Infrastructure", "Services", "Processing", "TniFinalDecisionWorker.cs");
        Assert.Contains("Superseded final decision mail skipped.", final);
        Assert.Contains("Approved — Closed", final);
        var workspace = Read("src", "TNI.Blazor", "Components", "Pages", "ApplicationWorkspace.razor");
        Assert.DoesNotContain("ReportDispatch:Enabled=true", workspace);
        Assert.DoesNotContain("Worker @", workspace);
        // Positive findings serialize severity as camelCase
        // ("information"); parsers must not default them to adverse.
        Assert.Contains("\"information\" => \"Information\"", hr);
        var hrDetails = Read("src", "TNI.Blazor", "Components", "Pages", "HrClaimDetails.razor");
        Assert.Contains("\"information\" => \"Information\"", hrDetails);
        Assert.Contains("verified and analysed — becoming current", hrDetails);
        Assert.Contains("latestAssessmentIds.Contains(report.AssessmentId)", hr);
        Assert.Contains("Closed queue email reflects the final decision mail", hr);
        Assert.Contains("job(?:[\\s_-]*(?:id|identifier|key|reference|ref)", hr);
        // v2 activation must use tracked documents: AsNoTracking mutations
        // never persisted, so v1 stayed current and v2 stayed pending.
        var processorSource = Read("src", "TNI.Infrastructure", "Services", "Processing", "ApplicationProcessingJobProcessor.cs");
        Assert.Contains("GetByApplicationIdForUpdateAsync", processorSource);
        Assert.Contains("ExecuteInTransactionAsync", processorSource);
        var documentRepository = Read("src", "TNI.Infrastructure", "Persistence", "Repositories", "TniApplicationDocumentRepository.cs");
        Assert.Contains("GetByApplicationIdForUpdateAsync", documentRepository);
        // Open queue: API returns "Mail Sent"; badge must recognise it and
        // employee+HR sent / completed dispatch must summarise as Mail Sent.
        var badge = Read("src", "TNI.Blazor", "Components", "Applications", "EmailStatusBadge.razor");
        Assert.Contains("\"mail sent\"", badge);
        Assert.Contains("employeeSent && hrSent", hr);
        Assert.Contains("TniReportDispatchStatus.Completed", hr);
        // Timeline job IDs in every format are stripped in API and HR UI.
        Assert.Contains("final|dispatch|processing|report|mail|background", hr);
        Assert.Contains("final|dispatch|processing|report|mail|background", hrDetails);
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "TNI.Intelligence.sln")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }
}
