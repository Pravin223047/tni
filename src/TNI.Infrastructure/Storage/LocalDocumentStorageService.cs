using System.Security.Cryptography;
using Microsoft.Extensions.Hosting;
using TNI.Application.Abstractions.Storage;

namespace TNI.Infrastructure.Storage;

public sealed class LocalDocumentStorageService : IDocumentStorageService
{
    private readonly string _storageRoot;

    public LocalDocumentStorageService(IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(environment);
        _storageRoot = Path.Combine(
            environment.ContentRootPath,
            "App_Data",
            "TniDocuments");
        Directory.CreateDirectory(_storageRoot);
    }

    public async Task<StoredDocumentResult> SaveAsync(
        Stream content,
        long maxAllowedBytes,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (!content.CanRead)
        {
            throw new ArgumentException(
                "The document stream must be readable.",
                nameof(content));
        }

        if (maxAllowedBytes <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxAllowedBytes));
        }

        var storageKey = $"local-documents/{Guid.NewGuid():N}";
        var filePath = GetFilePath(storageKey);
        Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);

        await using var output = new FileStream(
            filePath,
            FileMode.CreateNew,
            FileAccess.Write,
            FileShare.None,
            81920,
            FileOptions.Asynchronous);

        using var hash =
            IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[81920];
        long totalBytes = 0;
        while (true)
        {
            var bytesRead = await content.ReadAsync(
                buffer.AsMemory(0, buffer.Length),
                cancellationToken);
            if (bytesRead == 0)
            {
                break;
            }

            totalBytes += bytesRead;
            if (totalBytes > maxAllowedBytes)
            {
                throw new InvalidOperationException(
                    $"Document exceeds the maximum allowed size of {maxAllowedBytes} bytes.");
            }

            hash.AppendData(buffer, 0, bytesRead);
            await output.WriteAsync(
                buffer.AsMemory(0, bytesRead),
                cancellationToken);
        }

        if (totalBytes == 0)
        {
            throw new InvalidOperationException(
                "Empty documents cannot be uploaded.");
        }

        var sha256Hash =
            Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
        return new StoredDocumentResult(
            storageKey,
            totalBytes,
            sha256Hash);
    }

    public Task<Stream> OpenReadAsync(
        string storageKey,
        CancellationToken cancellationToken = default)
    {
        var filePath = GetFilePath(storageKey);
        try
        {
            Stream stream = new FileStream(
                filePath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                81920,
                FileOptions.Asynchronous);
            return Task.FromResult(stream);
        }
        catch (FileNotFoundException exception)
        {
            throw new DocumentStorageNotFoundException(exception);
        }
        catch (DirectoryNotFoundException exception)
        {
            throw new DocumentStorageNotFoundException(exception);
        }
    }

    public Task DeleteAsync(
        string storageKey,
        CancellationToken cancellationToken = default)
    {
        var filePath = GetFilePath(storageKey);
        if (File.Exists(filePath))
        {
            File.Delete(filePath);
        }
        return Task.CompletedTask;
    }

    public bool Contains(string storageKey) =>
        File.Exists(GetFilePath(storageKey));

    private string GetFilePath(string storageKey)
    {
        if (string.IsNullOrWhiteSpace(storageKey))
        {
            throw new ArgumentException(
                "The storage key is invalid.",
                nameof(storageKey));
        }

        var prefix = storageKey.StartsWith(
            "local-documents/",
            StringComparison.Ordinal)
                ? "local-documents/"
                : storageKey.StartsWith(
                    "documents/",
                    StringComparison.Ordinal)
                    ? "documents/"
                    : null;
        if (prefix is null)
        {
            throw new ArgumentException(
                "The storage key is invalid.",
                nameof(storageKey));
        }

        var fileName = storageKey[prefix.Length..];
        if (fileName.Length is 0 or > 200 ||
            fileName.Any(character =>
                character is '/' or '\\' or ':' or '<' or '>' or '|'
                or '*' or '?' or '"'))
        {
            throw new ArgumentException(
                "The storage key is invalid.",
                nameof(storageKey));
        }

        return Path.Combine(_storageRoot, fileName);
    }
}
