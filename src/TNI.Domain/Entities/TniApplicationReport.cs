using TNI.Domain.Enums;

namespace TNI.Domain.Entities;

public sealed class TniApplicationReport

{

    public Guid Id { get; private set; }

    public Guid ApplicationId { get; private set; }

    public Guid AssessmentId { get; private set; }

    public TniReportType ReportType { get; private set; }

    public string StorageKey { get; private set; } = string.Empty;

    public long FileSizeBytes { get; private set; }

    public string Sha256Hash { get; private set; } = string.Empty;

    public DateTime GeneratedAt { get; private set; }

    private TniApplicationReport()

    {

    }

    public static TniApplicationReport Create(

        Guid applicationId,

        Guid assessmentId,

        TniReportType reportType,

        string storageKey,

        long fileSizeBytes,

        string sha256Hash)

    {

        if (applicationId == Guid.Empty)

        {

            throw new ArgumentException(

                "A valid application ID is required.",

                nameof(applicationId));

        }

        if (assessmentId == Guid.Empty)

        {

            throw new ArgumentException(

                "A valid assessment ID is required.",

                nameof(assessmentId));

        }

        if (!Enum.IsDefined(reportType))

        {

            throw new ArgumentOutOfRangeException(

                nameof(reportType),

                "A valid report type is required.");

        }

        if (string.IsNullOrWhiteSpace(storageKey))

        {

            throw new ArgumentException(

                "A storage key is required.",

                nameof(storageKey));

        }

        if (fileSizeBytes <= 0)

        {

            throw new ArgumentOutOfRangeException(

                nameof(fileSizeBytes),

                "Report file size must be greater than zero.");

        }

        if (string.IsNullOrWhiteSpace(sha256Hash) ||

            sha256Hash.Length != 64)

        {

            throw new ArgumentException(

                "A valid SHA256 hash is required.",

                nameof(sha256Hash));

        }

        return new TniApplicationReport

        {

            Id = Guid.NewGuid(),

            ApplicationId = applicationId,

            AssessmentId = assessmentId,

            ReportType = reportType,

            StorageKey = storageKey.Trim(),

            FileSizeBytes = fileSizeBytes,

            Sha256Hash = sha256Hash.Trim().ToLowerInvariant(),

            GeneratedAt = DateTime.UtcNow

        };

    }

}
