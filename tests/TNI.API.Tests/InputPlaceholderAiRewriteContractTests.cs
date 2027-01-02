using System.Text.RegularExpressions;

namespace TNI.API.Tests;

public sealed partial class InputPlaceholderAiRewriteContractTests
{
    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "TNI.Intelligence.sln")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        return dir!.FullName;
    }

    private static string RepoFile(params string[] parts) =>
        File.ReadAllText(Path.Combine([RepoRoot(), .. parts])).Replace("\r\n", "\n");

    [Fact]
    public void EveryVisibleTextInputHasPlaceholder()
    {
        var components = Path.Combine(RepoRoot(), "src", "TNI.Blazor", "Components");
        var offenders = new List<string>();
        foreach (var file in Directory.EnumerateFiles(components, "*.razor", SearchOption.AllDirectories))
        {
            var source = File.ReadAllText(file);
            foreach (Match match in InputTagPattern().Matches(source))
            {
                var tag = match.Value;
                if (tag.Contains("type=\"hidden\"", StringComparison.OrdinalIgnoreCase) ||
                    tag.Contains("type=\"checkbox\"", StringComparison.OrdinalIgnoreCase) ||
                    tag.Contains("type=\"radio\"", StringComparison.OrdinalIgnoreCase) ||
                    tag.Contains("type=\"file\"", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (!PlaceholderPattern().IsMatch(tag))
                {
                    offenders.Add($"{Path.GetRelativePath(RepoRoot(), file)}: {tag[..Math.Min(120, tag.Length)]}");
                }
            }
        }

        Assert.Empty(offenders);
    }

    [Fact]
    public void ParagraphFieldsUseProfessionalAiRewrite()
    {
        string[] files =
        [
            RepoFile("src", "TNI.Blazor", "Components", "Pages", "TrainingApplicationForm.razor"),
            RepoFile("src", "TNI.Blazor", "Components", "Pages", "TrainingApplicationDetails.razor"),
            RepoFile("src", "TNI.Blazor", "Components", "Pages", "NewApplication.razor"),
            RepoFile("src", "TNI.Blazor", "Components", "Pages", "ApplicationWorkspace.razor"),
            RepoFile("src", "TNI.Blazor", "Components", "Pages", "HrClaimDetails.razor")
        ];
        Assert.Equal(13, files.Sum(file => CountOccurrences(file, "<TniProfessionalTextArea")));

        Assert.Contains("<TniProfessionalTextArea", RepoFile("src", "TNI.Blazor", "Components", "Pages", "Support.razor"));
        Assert.Contains("Saarthi.WelcomeMessage", RepoFile("src", "TNI.Blazor", "Components", "Admin", "AdminSection.razor"));
        Assert.Contains("OnSettingTextChanged", RepoFile("src", "TNI.Blazor", "Components", "Admin", "AdminSection.razor"));

        var component = RepoFile("src", "TNI.Blazor", "Components", "Shared", "TniProfessionalTextArea.razor");
        Assert.Contains("Rewrite professionally with AI", component);
        Assert.Contains("animate-spin", component);
        Assert.Contains("_text = original;", component);
        Assert.Contains("placeholder=\"@Placeholder\"", component);
    }

    [Fact]
    public void OwnTrainingDecisionDisabledAndUiStatesConsistent()
    {
        var details = RepoFile("src", "TNI.Blazor", "Components", "Pages", "TrainingApplicationDetails.razor");
        Assert.Contains("You cannot decide your own training application", details);
        Assert.Contains("disabled=\"@(_busy||_isOwn)\"", details);
        Assert.Contains("_decisionError=ex.Message", details);
        Assert.DoesNotContain("catch(Exception ex){_error=ex.Message;}finally{_busy=false;}", details);

        var adminLayout = RepoFile("src", "TNI.Blazor", "Components", "Layout", "AdminLayout.razor");
        Assert.Contains("Search training, Application ID or employee...", adminLayout);
        Assert.Contains("/api/training-applications/hr?search=", adminLayout);

        var navJs = RepoFile("src", "TNI.Blazor", "wwwroot", "tni-navigation.js");
        Assert.Contains("Route-shaped skeleton mirroring TniSkeletonVariantResolver", navJs);
        Assert.Contains("Never extend over a visible footer", navJs);
        Assert.DoesNotContain("row.repeat(6)", navJs);

        Assert.Contains("<EmptyState", RepoFile("src", "TNI.Blazor", "Components", "Shared", "TrainingApplicationList.razor"));
        Assert.Contains("<EmptyState", RepoFile("src", "TNI.Blazor", "Components", "Pages", "HrClaims.razor"));
        Assert.Contains("min-w-[110rem]", RepoFile("src", "TNI.Blazor", "Components", "Pages", "HrClaims.razor"));
        Assert.Contains("from=hr-training", RepoFile("src", "TNI.Blazor", "Components", "Layout", "DashboardLayout.razor"));
    }

    [Fact]
    public void RewriteEndpointIsAuthenticatedAndPreservesFacts()
    {
        var endpoint = RepoFile("src", "TNI.API", "Endpoints", "TniAiEndpoints.cs");
        Assert.Contains("/api/ai/rewrite-professional", endpoint);
        Assert.Contains(".RequireAuthorization()", endpoint);
        Assert.Contains(".RequireRateLimiting(\"support-ai\")", endpoint);
        Assert.Contains("Preserve the original meaning, facts, names, dates, amounts", endpoint);
        Assert.Contains("Your original text has not been changed", endpoint);
        Assert.Contains("MapTniAiEndpoints", RepoFile("src", "TNI.API", "Program.cs"));
    }

    [Fact]
    public void ManualDateEntryIsUncontrolledAndPreservesInvalidText()
    {
        var picker = RepoFile("src", "TNI.Blazor", "Components", "Shared", "TniDatePicker.razor");
        // Uncontrolled initial value: a parent rerender after a complete
        // dd/MM/yyyy commits must not overwrite the focused manual input.
        Assert.Contains("value=\"@_textInitial\"", picker);
        Assert.DoesNotContain("value=\"@_text\"", picker);
        Assert.Contains("@key=\"_inputKey\"", picker);
        Assert.Contains("SetTextProgrammatically(FormatValue(Value))", picker);
        // Invalid/future typed text stays visible for correction and the
        // stale bound value is cleared instead of being reformatted back.
        Assert.Contains("Preserve the typed text for correction", picker);
        Assert.Contains("await ClearBoundValueAsync();", picker);
        Assert.DoesNotContain("_text = FormatValue(Value);\n            return;", picker);
    }

    private static int CountOccurrences(string source, string value) =>
        source.Split(value, StringSplitOptions.None).Length - 1;

    [GeneratedRegex("<(?:input|textarea|InputText|InputTextArea|InputNumber|InputDate)\\b(?:[^>\"']|\"[^\"]*\"|'[^']*')*>", RegexOptions.IgnoreCase)]
    private static partial Regex InputTagPattern();

    [GeneratedRegex("(?<![:\\w-])placeholder\\s*=", RegexOptions.IgnoreCase)]
    private static partial Regex PlaceholderPattern();
}
