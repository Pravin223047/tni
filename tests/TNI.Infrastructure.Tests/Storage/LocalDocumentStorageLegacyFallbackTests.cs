using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using TNI.Application.Abstractions.Storage;
using TNI.Infrastructure.Storage;

namespace TNI.Infrastructure.Tests.Storage;

public sealed class LocalDocumentStorageLegacyFallbackTests
{
    [Fact]
    public async Task OpenRead_LegacyDocumentKey_UsesExistingRootLevelFile()
    {
        var root = CreateRoot();
        try
        {
            var service = new LocalDocumentStorageService(new TestEnvironment(root));
            var legacyFile = Path.Combine(root, "App_Data", "TniDocuments", "legacy-key");
            Directory.CreateDirectory(Path.GetDirectoryName(legacyFile)!);
            await File.WriteAllTextAsync(legacyFile, "legacy-content");

            await using var stream = await service.OpenReadAsync("documents/legacy-key");
            using var reader = new StreamReader(stream);

            Assert.Equal("legacy-content", await reader.ReadToEndAsync());
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public async Task ContainsAndDelete_SupportLegacyDocumentKey()
    {
        var root = CreateRoot();
        try
        {
            var service = new LocalDocumentStorageService(new TestEnvironment(root));
            var legacyFile = Path.Combine(root, "App_Data", "TniDocuments", "legacy-key");
            Directory.CreateDirectory(Path.GetDirectoryName(legacyFile)!);
            await File.WriteAllTextAsync(legacyFile, "legacy-content");

            Assert.True(service.Contains("documents/legacy-key"));

            await service.DeleteAsync("documents/legacy-key");

            Assert.False(File.Exists(legacyFile));
            Assert.False(service.Contains("documents/legacy-key"));
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public async Task OpenRead_PrefersNamespacedFile_WhenBothNamespacedAndLegacyExist()
    {
        var root = CreateRoot();
        try
        {
            var service = new LocalDocumentStorageService(new TestEnvironment(root));
            var legacyFile = Path.Combine(root, "App_Data", "TniDocuments", "legacy-key");
            var namespacedFile = Path.Combine(root, "App_Data", "TniDocuments", "documents", "legacy-key");

            Directory.CreateDirectory(Path.GetDirectoryName(legacyFile)!);
            Directory.CreateDirectory(Path.GetDirectoryName(namespacedFile)!);
            await File.WriteAllTextAsync(legacyFile, "legacy-content");
            await File.WriteAllTextAsync(namespacedFile, "new-content");

            await using var stream = await service.OpenReadAsync("documents/legacy-key");
            using var reader = new StreamReader(stream);

            Assert.Equal("new-content", await reader.ReadToEndAsync());
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public async Task Delete_RemovesBothCopies_WhenBothExist()
    {
        var root = CreateRoot();
        try
        {
            var service = new LocalDocumentStorageService(new TestEnvironment(root));
            var legacyFile = Path.Combine(root, "App_Data", "TniDocuments", "legacy-key");
            var namespacedFile = Path.Combine(root, "App_Data", "TniDocuments", "documents", "legacy-key");

            Directory.CreateDirectory(Path.GetDirectoryName(legacyFile)!);
            Directory.CreateDirectory(Path.GetDirectoryName(namespacedFile)!);
            await File.WriteAllTextAsync(legacyFile, "legacy-content");
            await File.WriteAllTextAsync(namespacedFile, "new-content");

            await service.DeleteAsync("documents/legacy-key");

            Assert.False(File.Exists(legacyFile));
            Assert.False(File.Exists(namespacedFile));
        }
        finally { Directory.Delete(root, true); }
    }

    [Theory]
    [InlineData("documents/../escape")]
    [InlineData("local-documents/../escape")]
    [InlineData("reports/../escape.pdf")]
    [InlineData("documents//bad")]
    public async Task LegacyFallback_RejectsTraversalAndMalformedKeys(string key)
    {
        var root = CreateRoot();
        try
        {
            var service = new LocalDocumentStorageService(new TestEnvironment(root));
            await Assert.ThrowsAsync<ArgumentException>(() => service.OpenReadAsync(key));
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public async Task OpenRead_DoesNotUseLegacyFallbackForNestedKeys()
    {
        var root = CreateRoot();
        try
        {
            var service = new LocalDocumentStorageService(new TestEnvironment(root));
            var nestedLegacyFile = Path.Combine(
                root,
                "App_Data",
                "TniDocuments",
                "a",
                "b");
            Directory.CreateDirectory(Path.GetDirectoryName(nestedLegacyFile)!);
            await File.WriteAllTextAsync(nestedLegacyFile, "legacy-content");

            await Assert.ThrowsAsync<DocumentStorageNotFoundException>(
                () => service.OpenReadAsync("documents/a/b"));
        }
        finally { Directory.Delete(root, true); }
    }

    private static string CreateRoot()
    {
        var root = Path.Combine(Path.GetTempPath(), "tni-legacy-storage-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return root;
    }

    private sealed class TestEnvironment(string root) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Development;
        public string ApplicationName { get; set; } = "TNI.Infrastructure.Tests";
        public string ContentRootPath { get; set; } = root;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
