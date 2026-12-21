namespace TNI.Application.Abstractions.Storage;

public sealed class DocumentStorageNotFoundException : Exception
{
    public DocumentStorageNotFoundException()
        : base("The stored document is no longer available.")
    {
    }

    public DocumentStorageNotFoundException(Exception innerException)
        : base("The stored document is no longer available.", innerException)
    {
    }
}
