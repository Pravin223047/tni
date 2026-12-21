namespace TNI.Application.Abstractions.Storage;
public interface IDocumentStorageService
{
    Task<StoredDocumentResult> SaveAsync(
        Stream content,
        long maxAllowedBytes,
        CancellationToken cancellationToken = default
    );
    Task<StoredDocumentResult> SaveAtAsync(
        Stream content,
        string storageKey,
        long maxAllowedBytes,
        string contentType,
        CancellationToken cancellationToken = default
    );
    Task<Stream> OpenReadAsync(
        string storageKey,
        CancellationToken cancellationToken = default
    );
    Task DeleteAsync(
        string storageKey,
        CancellationToken cancellationToken = default
    );
}
 