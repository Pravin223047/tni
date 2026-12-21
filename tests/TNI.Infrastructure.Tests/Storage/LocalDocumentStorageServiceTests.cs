using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using TNI.Application.Abstractions.Storage;
using TNI.Infrastructure.Storage;

namespace TNI.Infrastructure.Tests.Storage;

public sealed class LocalDocumentStorageServiceTests
{
    [Fact]
    public async Task SaveAndOpenRead_RoundTripsDocumentWithLocalKey()
    {
        var root = CreateTemporaryRoot();
        try
        {
            var service = new LocalDocumentStorageService(
                CreateEnvironment(root));
            var content = new byte[] { 1, 2, 3, 4 };

            var stored = await service.SaveAsync(
                new MemoryStream(content),
                1024);

            Assert.StartsWith("local-documents/", stored.StorageKey);
            Assert.Equal(content.Length, stored.FileSizeBytes);
            await using var read = await service.OpenReadAsync(stored.StorageKey);
            using var result = new MemoryStream();
            await read.CopyToAsync(result);
            Assert.Equal(content, result.ToArray());
        }
        finally
        {
            DeleteTemporaryRoot(root);
        }
    }

    [Fact]
    public async Task OpenRead_LegacyDocumentKey_UsesExistingLocalFile()
    {
        var root = CreateTemporaryRoot();
        try
        {
            var storageDirectory = Path.Combine(
                root,
                "App_Data",
                "TniDocuments");
            Directory.CreateDirectory(storageDirectory);
            await File.WriteAllBytesAsync(
                Path.Combine(storageDirectory, "legacy-key"),
                [5, 6, 7]);
            var service = new LocalDocumentStorageService(
                CreateEnvironment(root));

            await using var read = await service.OpenReadAsync(
                "documents/legacy-key");
            using var result = new MemoryStream();
            await read.CopyToAsync(result);

            Assert.Equal(new byte[] { 5, 6, 7 }, result.ToArray());
        }
        finally
        {
            DeleteTemporaryRoot(root);
        }
    }

    [Fact]
    public async Task OpenRead_MissingDocument_ThrowsStorageNotFoundException()
    {
        var root = CreateTemporaryRoot();
        try
        {
            var service = new LocalDocumentStorageService(
                CreateEnvironment(root));

            await Assert.ThrowsAsync<DocumentStorageNotFoundException>(
                () => service.OpenReadAsync(
                    "local-documents/missing-document"));
        }
        finally
        {
            DeleteTemporaryRoot(root);
        }
    }

    [Fact]
    public async Task Delete_RemovesSavedDocument()
    {
        var root = CreateTemporaryRoot();
        try
        {
            var service = new LocalDocumentStorageService(
                CreateEnvironment(root));
            var stored = await service.SaveAsync(
                new MemoryStream([8, 9]),
                1024);

            await service.DeleteAsync(stored.StorageKey);

            Assert.False(service.Contains(stored.StorageKey));
        }
        finally
        {
            DeleteTemporaryRoot(root);
        }
    }

    private static string CreateTemporaryRoot()
    {
        var root = Path.Combine(
            Path.GetTempPath(),
            "tni-document-storage-tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return root;
    }

    private static void DeleteTemporaryRoot(string root)
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static IHostEnvironment CreateEnvironment(string root) =>
        new TestHostEnvironment(root);

    private sealed class TestHostEnvironment(string root) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Development;
        public string ApplicationName { get; set; } = "TNI.Infrastructure.Tests";
        public string ContentRootPath { get; set; } = root;
        public IFileProvider ContentRootFileProvider { get; set; } =
            new NullFileProvider();
    }
}
