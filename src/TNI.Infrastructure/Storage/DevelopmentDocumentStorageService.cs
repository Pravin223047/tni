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

    public Task<StoredDocumentResult> SaveAtAsync(Stream content, string storageKey, long maxAllowedBytes, string contentType, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(storageKey);
        // Deterministic report artifacts are local in Development, matching the existing local document mode.
        if (storageKey.StartsWith("reports/", StringComparison.Ordinal))
            return _localStorage.SaveAtAsync(content, storageKey, maxAllowedBytes, contentType, cancellationToken);
        throw new ArgumentException("Deterministic SaveAtAsync is reserved for report keys.", nameof(storageKey));
    }

    public Task<Stream> OpenReadAsync(
        string storageKey,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(storageKey);
        if (storageKey.StartsWith("reports/", StringComparison.Ordinal) ||
            storageKey.StartsWith("local-documents/", StringComparison.Ordinal))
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
        if (storageKey.StartsWith("reports/", StringComparison.Ordinal) ||
            storageKey.StartsWith(
            "local-documents/",
            StringComparison.Ordinal) ||
            _localStorage.Contains(storageKey))
        {
            return _localStorage.DeleteAsync(storageKey, cancellationToken);
        }

        return _azureStorage.DeleteAsync(storageKey, cancellationToken);
    }
}
