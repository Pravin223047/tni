using Microsoft.EntityFrameworkCore;

using Microsoft.EntityFrameworkCore.Metadata.Builders;

using TNI.Domain.Entities;

namespace TNI.Infrastructure.Persistence.Configurations;

public sealed class TniNormalizedDocumentExtractionConfiguration

    : IEntityTypeConfiguration<TniNormalizedDocumentExtraction>

{

    public void Configure(

        EntityTypeBuilder<TniNormalizedDocumentExtraction> builder)

    {

        builder.ToTable("TniNormalizedDocumentExtractions");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)

            .ValueGeneratedNever();

        builder.Property(x => x.ExtractionId)

            .IsRequired();

        builder.Property(x => x.DocumentType)

            .HasMaxLength(100)

            .IsRequired();

        builder.Property(x => x.NormalizedDataJson)
            .IsRequired();
        builder.Property(x => x.MissingFieldsJson)
            .IsRequired();

        builder.Property(x => x.OverallConfidence)

            .IsRequired(false);

        builder.Property(x => x.NormalizedAt)

            .IsRequired();

        builder.HasOne<TniDocumentExtraction>()

            .WithMany()

            .HasForeignKey(x => x.ExtractionId)

            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.ExtractionId)

            .IsUnique();

        builder.HasIndex(x => x.NormalizedAt);

    }

}
