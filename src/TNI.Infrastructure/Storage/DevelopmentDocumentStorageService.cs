using TNI.Application.Abstractions.Storage;

namespace TNI.Infrastructure.Storage;

public sealed class DevelopmentDocumentStorageService : IDocumentStorageService
{
    private readonly LocalDocumentStorageService _localStorage;
    private readonly AzureBlobDocumentStorageService _azureStorage;

    public DevelopmentDocumentStorageService(
        LocalDocumentStorageService localStorage,
        AzureBlobDocumentStorageService azureStorage)
    {
        _localStorage = localStorage;
        _azureStorage = azureStorage;
    }

    public Task<StoredDocumentResult> SaveAsync(
        Stream content,
        long maxAllowedBytes,
        CancellationToken cancellationToken = default) =>
        _localStorage.SaveAsync(content, maxAllowedBytes, cancellationToken);

    public Task<Stream> OpenReadAsync(
        string storageKey,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(storageKey);
        if (storageKey.StartsWith(
            "local-documents/",
            StringComparison.Ordinal))
        {
            return _localStorage.OpenReadAsync(storageKey, cancellationToken);
        }

        if (_localStorage.Contains(storageKey))
        {
            return _localStorage.OpenReadAsync(storageKey, cancellationToken);
        }

        return _azureStorage.OpenReadAsync(storageKey, cancellationToken);
    }

    public Task DeleteAsync(
        string storageKey,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(storageKey);
        if (storageKey.StartsWith(
            "local-documents/",
            StringComparison.Ordinal) ||
            _localStorage.Contains(storageKey))
        {
            return _localStorage.DeleteAsync(storageKey, cancellationToken);
        }

        return _azureStorage.DeleteAsync(storageKey, cancellationToken);
    }
}
