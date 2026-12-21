namespace TNI.Application.Abstractions.Storage;
public interface IDocumentStorageService
{
    Task<StoredDocumentResult> SaveAsync(
        Stream content,
        long maxAllowedBytes,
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
 