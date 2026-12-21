using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TNI.Domain.Entities;

namespace TNI.Infrastructure.Persistence.Configurations;

public sealed class TniReportDispatchJobConfiguration : IEntityTypeConfiguration<TniReportDispatchJob>
{
    public void Configure(EntityTypeBuilder<TniReportDispatchJob> b)
    {
        b.ToTable("TniReportDispatchJobs");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Status).IsRequired();
        b.Property(x => x.AttemptCount).IsRequired();
        b.Property(x => x.LastErrorCode).HasMaxLength(80);
        b.Property(x => x.CreatedAtUtc).IsRequired();
        b.Property(x => x.UpdatedAtUtc).IsRequired();
        b.Property(x => x.NextAttemptAtUtc).IsRequired();
        b.HasOne<TniApplicationAssessment>().WithMany().HasForeignKey(x => x.AssessmentId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<TniApplication>().WithMany().HasForeignKey(x => x.ApplicationId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => x.AssessmentId).IsUnique();
        b.HasIndex(x => new { x.Status, x.NextAttemptAtUtc, x.UpdatedAtUtc });
    }
}
