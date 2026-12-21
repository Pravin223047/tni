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

    public Task<StoredDocumentResult> SaveAsync(Stream content, long maxAllowedBytes, CancellationToken cancellationToken = default) =>
        SaveCoreAsync(content, $"local-documents/{Guid.NewGuid():N}", maxAllowedBytes, cancellationToken);

    public Task<StoredDocumentResult> SaveAtAsync(Stream content, string storageKey, long maxAllowedBytes, string contentType, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(contentType)) throw new ArgumentException("Content type is required.", nameof(contentType));
        return SaveCoreAsync(content, storageKey, maxAllowedBytes, cancellationToken);
    }

    private async Task<StoredDocumentResult> SaveCoreAsync(Stream content, string storageKey, long maxAllowedBytes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (!content.CanRead) throw new ArgumentException("The document stream must be readable.", nameof(content));
        if (maxAllowedBytes <= 0) throw new ArgumentOutOfRangeException(nameof(maxAllowedBytes));
        var filePath = GetFilePath(storageKey);
        Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);
        var tempPath = filePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[81920]; long totalBytes = 0;
        try
        {
            await using (var output = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, FileOptions.Asynchronous))
            {
                while (true)
                {
                    var bytesRead = await content.ReadAsync(buffer.AsMemory(0, buffer.Length), cancellationToken);
                    if (bytesRead == 0) break;
                    totalBytes += bytesRead;
                    if (totalBytes > maxAllowedBytes) throw new InvalidOperationException($"Document exceeds the maximum allowed size of {maxAllowedBytes} bytes.");
                    hash.AppendData(buffer, 0, bytesRead);
                    await output.WriteAsync(buffer.AsMemory(0, bytesRead), cancellationToken);
                }
                if (totalBytes == 0) throw new InvalidOperationException("Empty documents cannot be uploaded.");
                await output.FlushAsync(cancellationToken);
            }
            File.Move(tempPath, filePath, overwrite: true);
            return new StoredDocumentResult(storageKey, totalBytes, Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant());
        }
        finally { if (File.Exists(tempPath)) File.Delete(tempPath); }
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

        var prefix = new[] { "local-documents/", "documents/", "reports/" }
            .FirstOrDefault(value => storageKey.StartsWith(value, StringComparison.Ordinal));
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
