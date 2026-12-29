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
        Assert.Contains("@bind-Value=\"Application.CertificationName\"", page);
        Assert.Contains("@bind-Value=\"Application.Category\"", page);
        // First-click validation: fields commit on input via a plain
        // ChangeEventArgs handler, never the invalid bind-event modifier.
        Assert.Contains("OnClaimTextInput(nameof(TniApplicationModel.CertificationName)", page);
        Assert.Contains("OnClaimNumberInput(nameof(TniApplicationModel.ApprovedAmount)", page);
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
        Assert.Contains("ScheduleTypingValidationRefresh", page);
        Assert.Contains("RefreshDocumentValidation", page);
        var workspace = File.ReadAllText(Path.Combine(root,
            "src", "TNI.Blazor", "Components", "Pages", "ApplicationWorkspace.razor"));
        Assert.Contains("await RunAutomaticWorkflowAsync(CancellationToken.None)", workspace);
        Assert.Contains("Retrying automatically", workspace);
        Assert.Contains("[overflow-wrap:anywhere]", workspace);
        Assert.Contains("Sent to mail server", File.ReadAllText(Path.Combine(root,
            "src", "TNI.Blazor", "Components", "Applications", "EmailStatusBadge.razor")));
        Assert.Contains("RecipientRejected", File.ReadAllText(Path.Combine(root,
            "src", "TNI.Infrastructure", "Services", "Email", "ReportEmailDeliveryService.cs")));
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "TNI.Intelligence.sln")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }
}
