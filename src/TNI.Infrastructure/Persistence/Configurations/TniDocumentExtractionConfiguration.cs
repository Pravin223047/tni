using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TNI.Domain.Entities;
namespace TNI.Infrastructure.Persistence.Configurations;

public sealed class TniDocumentExtractionConfiguration
   : IEntityTypeConfiguration<TniDocumentExtraction>
{
    public void Configure(
        EntityTypeBuilder<TniDocumentExtraction> builder)
    {
        builder.ToTable("TniDocumentExtractions");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id)
            .ValueGeneratedNever();
        builder.Property(x => x.DocumentId)
            .IsRequired();
        builder.Property(x => x.ModelId)
            .IsRequired()
            .HasMaxLength(100);
        builder.Property(x => x.Content)
            .IsRequired();
        builder.Property(x => x.FieldsJson)
            .IsRequired();
        builder.Property(x => x.PagesJson)
            .IsRequired();
        builder.Property(x => x.TablesJson)
            .IsRequired();
        builder.Property(x => x.AnalyzedAt)
            .IsRequired();
        // One document version can have multiple analysis records.
        builder.HasOne<TniApplicationDocument>()
            .WithMany()
            .HasForeignKey(x => x.DocumentId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => x.DocumentId);
        builder.HasIndex(x => new
        {
            x.DocumentId,
            x.AnalyzedAt
        });
    }
}