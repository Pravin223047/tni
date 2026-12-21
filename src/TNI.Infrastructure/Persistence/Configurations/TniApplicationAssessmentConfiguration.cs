using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TNI.Domain.Entities;

namespace TNI.Infrastructure.Persistence.Configurations;
public sealed class TniApplicationAssessmentConfiguration : IEntityTypeConfiguration<TniApplicationAssessment>
{
    public void Configure(
        EntityTypeBuilder<TniApplicationAssessment> builder)
    {
        builder.ToTable("TniApplicationAssessments");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id)
            .ValueGeneratedNever();
        builder.Property(x => x.ApplicationId)
            .IsRequired();
        builder.Property(x => x.AssessmentJson)
            .IsRequired();
        builder.Property(x => x.ExtractionReferencesJson)
            .IsRequired();
        builder.Property(x => x.EvidenceFingerprint)
            .HasMaxLength(64)
            .IsRequired();
        builder.Property(x => x.PolicyVersion)
            .HasMaxLength(50)
            .IsRequired();
        builder.Property(x => x.AssessedAt)
            .IsRequired();
        builder.HasOne<TniApplication>()
            .WithMany()
            .HasForeignKey(x => x.ApplicationId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new
        {
            x.ApplicationId,
            x.AssessedAt
        });
        builder.HasIndex(x => new
        {
            x.ApplicationId,
            x.EvidenceFingerprint,
            x.PolicyVersion
        }).IsUnique();
    }
}
