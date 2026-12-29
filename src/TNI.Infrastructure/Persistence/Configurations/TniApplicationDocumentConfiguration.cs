using Microsoft.EntityFrameworkCore;

using Microsoft.EntityFrameworkCore.Metadata.Builders;

using TNI.Domain.Entities;

using TNI.Infrastructure.Identity;

namespace TNI.Infrastructure.Persistence.Configurations;

public class TniApplicationDocumentConfiguration

    : IEntityTypeConfiguration<TniApplicationDocument>

{

    public void Configure(

        EntityTypeBuilder<TniApplicationDocument> builder)

    {

        builder.ToTable("TniApplicationDocuments");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)

            .ValueGeneratedNever();

        // Application relationship

        builder.Property(x => x.ApplicationId)

            .IsRequired();

        builder.Property(x => x.UploadedByUserId)

            .IsRequired();

        // Document information

        builder.Property(x => x.DocumentType)

            .HasConversion<int>()

            .IsRequired();

        builder.Property(x => x.OriginalFileName)

            .IsRequired()

            .HasMaxLength(255);

        builder.Property(x => x.StorageKey)

            .IsRequired()

            .HasMaxLength(500);

        builder.Property(x => x.ContentType)

            .IsRequired()

            .HasMaxLength(150);

        builder.Property(x => x.FileSizeBytes)

            .IsRequired();

        builder.Property(x => x.Sha256Hash)

            .IsRequired()

            .HasMaxLength(64);

        // Verification information

        builder.Property(x => x.VerificationStatus)

            .HasConversion<int>()

            .IsRequired();

        builder.Property(x => x.VerificationNotes)

            .HasMaxLength(2000);
        builder.Property(x => x.ReplacementUnlockReason).HasMaxLength(1000);
        builder.Ignore(x => x.IsReplacementUnlocked);

        // Audit information

        builder.Property(x => x.UploadedAt)

            .IsRequired();

        builder.Property(x => x.UpdatedAt)

            .IsRequired();
        
        // Document versioning configuration

        builder.Property(x => x.VersionNumber)

            .IsRequired()

            .HasDefaultValue(1);

        builder.Property(x => x.IsCurrent)

            .IsRequired()

            .HasDefaultValue(true);

        builder.Property(x => x.IsPendingReplacement)

            .IsRequired()

            .HasDefaultValue(false);

        builder.Property(x => x.SupersededAt);

        builder.Property(x => x.ReplacedByDocumentId);

        builder.Property(d => d.ProcessingAttemptCount)
        .IsRequired()
        .HasDefaultValue(0);

        builder.Property(d => d.ProcessingStartedAt);

        builder.Property(d => d.ProcessingHeartbeatAt)
        .IsRequired(false);

        builder.Property(d => d.LastFailureAt);

        builder.Property(d => d.LastFailureReason)
        .HasMaxLength(2000);

        builder.Property(d => d.NextRetryAt);
        builder.Property(d => d.AnalysisLeaseId);
        builder.Property(d => d.AnalysisLeaseExpiresAtUtc);

        // Efficient application document lookup

        builder.HasIndex(x => x.ApplicationId);

        // Efficient verification filtering

        builder.HasIndex(x => x.VerificationStatus);

        // Only one current document of each type per application

        builder.HasIndex(x => new

        {

            x.ApplicationId,
            x.DocumentType

        })
        .IsUnique()
        .HasFilter("[IsCurrent] = 1");

        builder.HasIndex(x => new
        {
            x.ApplicationId,
            x.DocumentType,
            x.VersionNumber
        })
        .IsUnique();

        builder.HasIndex(d => new
        {
            d.VerificationStatus,
            d.NextRetryAt
        });

        builder.HasOne<ApplicationUser>()

            .WithMany()

            .HasForeignKey(x => x.UploadedByUserId)

            .OnDelete(DeleteBehavior.Restrict);

    }

}