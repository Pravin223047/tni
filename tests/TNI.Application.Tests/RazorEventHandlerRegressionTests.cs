using System.Text.RegularExpressions;

namespace TNI.Application.Tests;

// Regression guard for the runtime crash
// "Unable to cast object of type ChangeEventArgs to type String":
// native input/select/textarea elements must use explicit typed
// ChangeEventArgs handlers, never generated plain @bind delegates.
public sealed class RazorEventHandlerRegressionTests
{
    [Fact]
    public void NativeElementsDoNotUsePlainBind()
    {
        var root = FindRepositoryRoot();
        var components = Path.Combine(root, "src", "TNI.Blazor", "Components");
        var offenders = Directory.EnumerateFiles(components, "*.razor", SearchOption.AllDirectories)
            .Where(file => Regex.IsMatch(File.ReadAllText(file), @"<(input|select|textarea)\b[^>]*@bind(?!-Value)"))
            .Select(file => Path.GetRelativePath(root, file))
            .ToArray();

        Assert.Empty(offenders);
    }

    [Fact]
    public void NativeEventHandlersAreTypedChangeEventArgs()
    {
        var root = FindRepositoryRoot();
        var components = Path.Combine(root, "src", "TNI.Blazor", "Components");
        foreach (var file in Directory.EnumerateFiles(components, "*.razor", SearchOption.AllDirectories))
        {
            var text = File.ReadAllText(file);
            foreach (Match match in Regex.Matches(text, @"@on(?:input|change)=""(\w+)"""))
            {
                var handler = match.Groups[1].Value;
                Assert.Contains($"{handler}(ChangeEventArgs", text);
            }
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
