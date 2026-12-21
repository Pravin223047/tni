using Microsoft.EntityFrameworkCore;

using Microsoft.EntityFrameworkCore.Metadata.Builders;

using TNI.Domain.Entities;

namespace TNI.Infrastructure.Persistence.Configurations;

public sealed class TniApplicationReportConfiguration

    : IEntityTypeConfiguration<TniApplicationReport>

{

    public void Configure(

        EntityTypeBuilder<TniApplicationReport> builder)

    {

        builder.ToTable("TniApplicationReports");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)

            .ValueGeneratedNever();

        builder.Property(x => x.ApplicationId)

            .IsRequired();

        builder.Property(x => x.AssessmentId)

            .IsRequired();

        builder.Property(x => x.ReportType)

            .IsRequired();

        builder.Property(x => x.StorageKey)

            .HasMaxLength(200)

            .IsRequired();

        builder.Property(x => x.FileSizeBytes)

            .IsRequired();

        builder.Property(x => x.Sha256Hash)

            .HasMaxLength(64)

            .IsRequired();

        builder.Property(x => x.GeneratedAt)

            .IsRequired();

        builder.HasOne<TniApplication>()

            .WithMany()

            .HasForeignKey(x => x.ApplicationId)

            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<TniApplicationAssessment>()

            .WithMany()

            .HasForeignKey(x => x.AssessmentId)

            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new

        {

            x.ApplicationId,

            x.GeneratedAt

        });

        builder.HasIndex(x => x.AssessmentId);

    }

}
