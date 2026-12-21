using System.Security.Cryptography;
using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Microsoft.Extensions.Configuration;
using TNI.Application.Abstractions.Storage;

namespace TNI.Infrastructure.Storage;
public sealed class AzureBlobDocumentStorageService : IDocumentStorageService
{
    private const int BufferSize = 81920;
    private readonly BlobContainerClient _containerClient;
    public AzureBlobDocumentStorageService(
        BlobServiceClient blobServiceClient,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(blobServiceClient);
        ArgumentNullException.ThrowIfNull(configuration);
        var containerName =
            configuration["AzureBlobStorage:ContainerName"];
        if (string.IsNullOrWhiteSpace(containerName))
        {
            throw new InvalidOperationException(
                "Azure Blob Storage container name is not configured.");
        }
        _containerClient =
            blobServiceClient.GetBlobContainerClient(containerName);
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
            throw new ArgumentOutOfRangeException(
                nameof(maxAllowedBytes));
        }
        using var memoryStream = new MemoryStream();
        using var hash =
            IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[BufferSize];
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
                    $"Document exceeds the maximum allowed size of " +
                    $"{maxAllowedBytes} bytes.");
            }
            hash.AppendData(buffer, 0, bytesRead);
            await memoryStream.WriteAsync(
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
        // The key contains no employee-provided filename or personal data.
        var storageKey = $"documents/{Guid.NewGuid():N}";
        memoryStream.Position = 0;
        var blobClient =
            _containerClient.GetBlobClient(storageKey);
        await blobClient.UploadAsync(
            memoryStream,
            new BlobUploadOptions
            {
                HttpHeaders = new BlobHttpHeaders
                {
                    ContentType = "application/octet-stream"
                }
            },
            cancellationToken);
        return new StoredDocumentResult(
            storageKey,
            totalBytes,
            sha256Hash);
    }
    public async Task<Stream> OpenReadAsync(
        string storageKey,
        CancellationToken cancellationToken = default)
    {
        ValidateStorageKey(storageKey);
        var blobClient =
            _containerClient.GetBlobClient(storageKey);
        try
        {
            return await blobClient.OpenReadAsync(
                cancellationToken: cancellationToken);
        }
        catch (RequestFailedException exception) when (exception.Status == 404)
        {
            throw new DocumentStorageNotFoundException(exception);
        }
    }
    public async Task DeleteAsync(

        string storageKey,
        CancellationToken cancellationToken = default)
    {
        ValidateStorageKey(storageKey);
        var blobClient =
            _containerClient.GetBlobClient(storageKey);
        await blobClient.DeleteIfExistsAsync(
            DeleteSnapshotsOption.IncludeSnapshots,
            cancellationToken: cancellationToken);
    }
    private static void ValidateStorageKey(string storageKey)
    {
        if (string.IsNullOrWhiteSpace(storageKey) ||
            !storageKey.StartsWith(
                "documents/",
                StringComparison.Ordinal) ||
            storageKey.Length > 200)
        {
            throw new ArgumentException(
                "The storage key is invalid.",
                nameof(storageKey));
        }
    }
}
 