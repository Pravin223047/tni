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

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "TNI.Intelligence.sln")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }
}
