using System.Security.Cryptography;
using Microsoft.Extensions.Hosting;
using TNI.Application.Abstractions.Storage;

namespace TNI.Infrastructure.Storage;

public sealed class LocalDocumentStorageService : IDocumentStorageService
{
    private const int MaximumStorageKeyLength = 512;
    private const int MaximumSegmentLength = 128;

    private static readonly HashSet<char> InvalidSegmentCharacters =
    [
        '/', '\\', ':', '<', '>', '|', '*', '?', '"'
    ];

    private readonly string _storageRoot;
    private readonly string _storageRootWithSeparator;

    public LocalDocumentStorageService(IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(environment);

        _storageRoot = Path.GetFullPath(Path.Combine(
            environment.ContentRootPath,
            "App_Data",
            "TniDocuments"));

        _storageRootWithSeparator = Path.TrimEndingDirectorySeparator(_storageRoot)
            + Path.DirectorySeparatorChar;

        Directory.CreateDirectory(_storageRoot);
    }

    public Task<StoredDocumentResult> SaveAsync(
        Stream content,
        long maxAllowedBytes,
        CancellationToken cancellationToken = default) =>
        SaveCoreAsync(
            content,
            $"local-documents/{Guid.NewGuid():N}",
            maxAllowedBytes,
            cancellationToken);

    public Task<StoredDocumentResult> SaveAtAsync(
        Stream content,
        string storageKey,
        long maxAllowedBytes,
        string contentType,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(contentType))
            throw new ArgumentException("Content type is required.", nameof(contentType));

        return SaveCoreAsync(content, storageKey, maxAllowedBytes, cancellationToken);
    }

    private async Task<StoredDocumentResult> SaveCoreAsync(
        Stream content,
        string storageKey,
        long maxAllowedBytes,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (!content.CanRead)
            throw new ArgumentException("The document stream must be readable.", nameof(content));
        if (maxAllowedBytes <= 0)
            throw new ArgumentOutOfRangeException(nameof(maxAllowedBytes));

        // All new writes use the namespaced path. Legacy fallback is read/delete only.
        var filePath = GetNamespacedFilePath(storageKey);
        Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);

        var tempPath = filePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[81920];
        long totalBytes = 0;

        try
        {
            await using (var output = new FileStream(
                tempPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                81920,
                FileOptions.Asynchronous))
            {
                while (true)
                {
                    var bytesRead = await content.ReadAsync(
                        buffer.AsMemory(0, buffer.Length),
                        cancellationToken);

                    if (bytesRead == 0)
                        break;

                    totalBytes += bytesRead;
                    if (totalBytes > maxAllowedBytes)
                    {
                        throw new InvalidOperationException(
                            $"Document exceeds the maximum allowed size of {maxAllowedBytes} bytes.");
                    }

                    hash.AppendData(buffer, 0, bytesRead);
                    await output.WriteAsync(buffer.AsMemory(0, bytesRead), cancellationToken);
                }

                if (totalBytes == 0)
                    throw new InvalidOperationException("Empty documents cannot be uploaded.");

                await output.FlushAsync(cancellationToken);
            }

            File.Move(tempPath, filePath, overwrite: true);

            return new StoredDocumentResult(
                storageKey,
                totalBytes,
                Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant());
        }
        finally
        {
            if (File.Exists(tempPath))
                File.Delete(tempPath);
        }
    }

    public Task<Stream> OpenReadAsync(
        string storageKey,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var namespacedPath = GetNamespacedFilePath(storageKey);
        var selectedPath = File.Exists(namespacedPath)
            ? namespacedPath
            : GetLegacyFallbackPath(storageKey) is { } legacyPath && File.Exists(legacyPath)
                ? legacyPath
                : namespacedPath;

        try
        {
            Stream stream = new FileStream(
                selectedPath,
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
        cancellationToken.ThrowIfCancellationRequested();

        var namespacedPath = GetNamespacedFilePath(storageKey);
        if (File.Exists(namespacedPath))
            File.Delete(namespacedPath);

        // Remove the legacy copy too, if present, so it cannot reappear as a fallback
        // after the newer namespaced copy is deleted.
        var legacyPath = GetLegacyFallbackPath(storageKey);
        if (legacyPath is not null && File.Exists(legacyPath))
            File.Delete(legacyPath);

        return Task.CompletedTask;
    }

    public bool Contains(string storageKey)
    {
        var namespacedPath = GetNamespacedFilePath(storageKey);
        if (File.Exists(namespacedPath))
            return true;

        var legacyPath = GetLegacyFallbackPath(storageKey);
        return legacyPath is not null && File.Exists(legacyPath);
    }

    private string GetNamespacedFilePath(string storageKey)
    {
        var segments = ValidateAndGetSegments(storageKey);
        var candidate = Path.GetFullPath(Path.Combine(
            new[] { _storageRoot }.Concat(segments).ToArray()));

        EnsureInsideStorageRoot(candidate, storageKey);
        return candidate;
    }

    /// <summary>
    /// Compatibility path for files written by the previous implementation,
    /// which stripped documents/ or local-documents/ before saving.
    /// Only one-segment legacy keys are eligible for fallback.
    /// </summary>
    private string? GetLegacyFallbackPath(string storageKey)
    {
        var segments = ValidateAndGetSegments(storageKey);
        if (segments.Length != 2 ||
            (segments[0] != "documents" && segments[0] != "local-documents"))
        {
            return null;
        }

        var candidate = Path.GetFullPath(Path.Combine(_storageRoot, segments[1]));
        EnsureInsideStorageRoot(candidate, storageKey);
        return candidate;
    }

    private static string[] ValidateAndGetSegments(string storageKey)
    {
        if (string.IsNullOrWhiteSpace(storageKey) ||
            storageKey.Length > MaximumStorageKeyLength)
        {
            throw InvalidStorageKey();
        }

        var allowedPrefixes = new[]
        {
            "local-documents",
            "documents",
            "reports"
        };

        var segments = storageKey.Split('/');
        if (segments.Length < 2 || !allowedPrefixes.Contains(segments[0], StringComparer.Ordinal))
            throw InvalidStorageKey();

        foreach (var segment in segments)
        {
            if (string.IsNullOrWhiteSpace(segment) ||
                segment.Length > MaximumSegmentLength ||
                segment is "." or ".." ||
                segment.Any(character =>
                    char.IsControl(character) ||
                    InvalidSegmentCharacters.Contains(character) ||
                    (Path.DirectorySeparatorChar != '/' && character == Path.DirectorySeparatorChar) ||
                    (Path.AltDirectorySeparatorChar != '/' && character == Path.AltDirectorySeparatorChar)))
            {
                throw InvalidStorageKey();
            }
        }

        return segments;
    }

    private void EnsureInsideStorageRoot(string candidate, string storageKey)
    {
        if (!candidate.StartsWith(
                _storageRootWithSeparator,
                OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
        {
            throw InvalidStorageKey();
        }
    }

    private static ArgumentException InvalidStorageKey() =>
        new("The storage key is invalid.", "storageKey");
}
