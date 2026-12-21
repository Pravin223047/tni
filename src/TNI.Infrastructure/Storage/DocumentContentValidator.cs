using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

using TNI.Application.Abstractions.Documents;

namespace TNI.Infrastructure.Storage;

public sealed class DocumentContentValidator : IDocumentContentValidator
{
    public async Task ValidateAsync(
        Stream content,
        string originalFileName,
        string contentType,
        long fileSizeBytes,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (string.IsNullOrWhiteSpace(originalFileName))
            throw new ArgumentException(
                "File name is required.", nameof(originalFileName));

        if (string.IsNullOrWhiteSpace(contentType))
            throw new ArgumentException(
                "Content type is required.", nameof(contentType));

        if (fileSizeBytes <= 0 ||
            fileSizeBytes > 10 * 1024 * 1024)
        {
            throw new InvalidDataException(
                "File size must be between 1 byte and 10 MB.");
        }

        if (!content.CanRead || !content.CanSeek)
        {
            throw new InvalidDataException(
                "The document stream must be readable and seekable.");
        }

        if (content.Length != fileSizeBytes)
        {
            throw new InvalidDataException(
                "The uploaded file size does not match the supplied file size.");
        }

        var extension = Path.GetExtension(originalFileName)
            .ToLowerInvariant();

        var expectedType = extension switch
        {
            ".pdf" => "application/pdf",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".png" => "image/png",
            _ => throw new InvalidDataException(
                "Only PDF, JPG, JPEG and PNG files are allowed.")

        };

        if (!string.Equals(
                contentType,
                expectedType,
                StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException(
                "File extension and content type do not match.");
        }

        var originalPosition = content.Position;

        try
        {
            var header = new byte[8];
            var bytesRead = await content.ReadAsync(
                header.AsMemory(0, header.Length),
                cancellationToken);
            var isValid = extension switch
            {
                ".pdf" => bytesRead >= 5 &&
                          header[0] == 0x25 &&
                          header[1] == 0x50 &&
                          header[2] == 0x44 &&
                          header[3] == 0x46 &&
                          header[4] == 0x2D,

                ".jpg" or ".jpeg" => bytesRead >= 3 &&
                                     header[0] == 0xFF &&
                                     header[1] == 0xD8 &&
                                     header[2] == 0xFF,

                ".png" => bytesRead >= 8 &&
                          header[0] == 0x89 &&
                          header[1] == 0x50 &&
                          header[2] == 0x4E &&
                          header[3] == 0x47 &&
                          header[4] == 0x0D &&
                          header[5] == 0x0A &&
                          header[6] == 0x1A &&
                          header[7] == 0x0A,
                _ => false
            };

            if (!isValid)
            {
                throw new InvalidDataException(
                    "The uploaded file content does not match its file type.");
            }
        }
        finally
        {
            content.Position = originalPosition;
        }

    }

}
 