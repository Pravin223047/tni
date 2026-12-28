using TNI.Domain.Entities;

namespace TNI.Application.Features.Applications.Queries.Shared;

/// <summary>Selects one visible document per required type, preferring the latest pending replacement, then current, then latest stored version.</summary>
public static class ApplicationDocumentSelection
{
    public static IReadOnlyList<TniApplicationDocument> SelectVisible(IEnumerable<TniApplicationDocument> documents)
    {
        ArgumentNullException.ThrowIfNull(documents);
        return documents
            .GroupBy(document => document.DocumentType)
            .Select(group => group
                .OrderByDescending(document => document.IsPendingReplacement)
                .ThenByDescending(document => document.IsCurrent)
                .ThenByDescending(document => document.VersionNumber)
                .ThenByDescending(document => document.UploadedAt)
                .First())
            .OrderBy(document => document.DocumentType)
            .ToArray();
    }
}
