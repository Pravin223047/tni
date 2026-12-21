using Microsoft.EntityFrameworkCore;

using Microsoft.EntityFrameworkCore.Metadata.Builders;

using TNI.Domain.Entities;

namespace TNI.Infrastructure.Persistence.Configurations;

public sealed class TniSemanticDocumentExtractionConfiguration

    : IEntityTypeConfiguration<TniSemanticDocumentExtraction>

{

    public void Configure(

        EntityTypeBuilder<TniSemanticDocumentExtraction> builder)

    {

        builder.ToTable("TniSemanticDocumentExtractions");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)

            .ValueGeneratedNever();

        builder.Property(x => x.ExtractionId)

            .IsRequired();

        builder.Property(x => x.DocumentType)

            .IsRequired();

        builder.Property(x => x.ProviderName)

            .HasMaxLength(100)

            .IsRequired();

        builder.Property(x => x.ModelId)

            .HasMaxLength(150)

            .IsRequired();

        builder.Property(x => x.FieldsJson)

            .IsRequired();

        builder.Property(x => x.OverallConfidence);

        builder.Property(x => x.AnalyzedAt)

            .IsRequired();

        builder.HasOne<TniDocumentExtraction>()

            .WithMany()

            .HasForeignKey(x => x.ExtractionId)

            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.ExtractionId);

        builder.HasIndex(x => new

        {

            x.ExtractionId,

            x.AnalyzedAt

        });

    }

}
