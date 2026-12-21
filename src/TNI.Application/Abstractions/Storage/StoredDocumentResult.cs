namespace TNI.Application.Abstractions.Storage;

public sealed record StoredDocumentResult(
    string StorageKey,
    long FileSizeBytes,
    string Sha256Hash
    );