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
        Assert.Contains("Toasts.Validation(StepError)", page);
        Assert.Contains("Claim details accepted", page);
        Assert.Contains("@bind-Value=\"Application.CertificationName\"", page);
        Assert.Contains("@bind-Value=\"Application.Category\"", page);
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
        Assert.Contains("BuildValidationSummary", page);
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

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "TNI.Intelligence.sln")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }
}
