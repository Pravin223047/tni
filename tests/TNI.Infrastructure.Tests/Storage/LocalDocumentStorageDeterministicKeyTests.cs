using System.Security.Cryptography;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using TNI.Infrastructure.Storage;

namespace TNI.Infrastructure.Tests.Storage;

public sealed class LocalDocumentStorageDeterministicKeyTests
{
    [Fact]
    public async Task SaveAtAsync_UsesExactNestedKeyAndComputesSha256()
    {
        var root = CreateRoot();
        try
        {
            var service = new LocalDocumentStorageService(new Env(root));
            var bytes = "synthetic-pdf"u8.ToArray();
            const string key = "reports/assessment/employee.pdf";

            var result = await service.SaveAtAsync(
                new MemoryStream(bytes), key, 1024, "application/pdf");

            Assert.Equal(key, result.StorageKey);
            Assert.Equal(
                Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(),
                result.Sha256Hash);
            Assert.True(service.Contains(key));

            var replacement = "replacement"u8.ToArray();
            var second = await service.SaveAtAsync(
                new MemoryStream(replacement), key, 1024, "application/pdf");

            Assert.Equal(key, second.StorageKey);
            Assert.Equal(
                Convert.ToHexString(SHA256.HashData(replacement)).ToLowerInvariant(),
                second.Sha256Hash);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Theory]
    [InlineData("reports/../escape.pdf")]
    [InlineData("reports/a/../../escape.pdf")]
    [InlineData("reports//employee.pdf")]
    [InlineData("reports/./employee.pdf")]
    [InlineData("reports/folder\\employee.pdf")]
    [InlineData("unknown/assessment/employee.pdf")]
    [InlineData("reports/")]
    public async Task SaveAtAsync_RejectsTraversalOrMalformedKey(string key)
    {
        var root = CreateRoot();
        try
        {
            var service = new LocalDocumentStorageService(new Env(root));
            await Assert.ThrowsAsync<ArgumentException>(() =>
                service.SaveAtAsync(new MemoryStream([1]), key, 10, "application/pdf"));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task SaveAtAsync_KeepsPrefixFoldersSeparate()
    {
        var root = CreateRoot();
        try
        {
            var service = new LocalDocumentStorageService(new Env(root));
            const string documentKey = "documents/shared/file.pdf";
            const string reportKey = "reports/shared/file.pdf";

            await service.SaveAtAsync(
                new MemoryStream("document"u8.ToArray()),
                documentKey, 100, "application/pdf");

            await service.SaveAtAsync(
                new MemoryStream("report"u8.ToArray()),
                reportKey, 100, "application/pdf");

            await using var document = await service.OpenReadAsync(documentKey);
            await using var report = await service.OpenReadAsync(reportKey);

            using var documentReader = new StreamReader(document);
            using var reportReader = new StreamReader(report);

            Assert.Equal("document", await documentReader.ReadToEndAsync());
            Assert.Equal("report", await reportReader.ReadToEndAsync());
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task SaveAtAsync_RejectsOversizedContent()
    {
        var root = CreateRoot();
        try
        {
            var service = new LocalDocumentStorageService(new Env(root));
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                service.SaveAtAsync(new MemoryStream([1, 2, 3]), "reports/a.pdf", 2, "application/pdf"));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static string CreateRoot()
    {
        var root = Path.Combine(
            Path.GetTempPath(),
            "tni-report-tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return root;
    }

    private sealed class Env(string root) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Development;
        public string ApplicationName { get; set; } = "Tests";
        public string ContentRootPath { get; set; } = root;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
