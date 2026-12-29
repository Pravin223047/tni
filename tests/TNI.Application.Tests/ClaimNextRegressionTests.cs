namespace TNI.Application.Tests;

// Regression guard: valid claim Next must never look silently dead.
// The step check reads visible values in one capped interop call, a
// slow duplicate lookup warns instead of trapping the step, and the
// Next row keeps clearance above the fixed Saarthi launcher.
public sealed class ClaimNextRegressionTests
{
    [Fact]
    public void ClaimStepCheckIsSingleCallAndNonBlocking()
    {
        var root = FindRepositoryRoot();
        var page = File.ReadAllText(Path.Combine(root,
            "src", "TNI.Blazor", "Components", "Pages", "NewApplication.razor"));
        var script = File.ReadAllText(Path.Combine(root,
            "src", "TNI.Blazor", "wwwroot", "tni-navigation.js"));

        Assert.Contains("tniNavigation.inputValues", page);
        Assert.DoesNotContain("\"tniNavigation.inputValue\"", page);
        Assert.Contains("function inputValues", script);
        Assert.Contains("mb-24 scroll-mb-32", page);
        Assert.DoesNotContain("Please click Next again.\";\n                Toasts.Warning(StepError, \"Duplicate check\")", page);
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "TNI.Intelligence.sln")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }
}
