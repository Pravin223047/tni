using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TNI.Domain.Entities;

namespace TNI.Infrastructure.Persistence.Configurations;

public sealed class TniApplicationProcessingJobConfiguration : IEntityTypeConfiguration<TniApplicationProcessingJob>
{
    public void Configure(EntityTypeBuilder<TniApplicationProcessingJob> b)
    {
        b.ToTable("TniApplicationProcessingJobs");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.IdempotencyKey).HasMaxLength(120).IsRequired();
        b.Property(x => x.Status).HasConversion<int>().IsRequired();
        b.Property(x => x.AttemptCount).IsRequired();
        b.Property(x => x.MaxAttempts).IsRequired();
        b.Property(x => x.CreatedAtUtc).IsRequired();
        b.Property(x => x.UpdatedAtUtc).IsRequired();
        b.Property(x => x.NextAttemptAtUtc).IsRequired();
        b.Property(x => x.LastErrorCode).HasMaxLength(80);
        b.Property(x => x.ProgressPercent).IsRequired().HasDefaultValue(0);
        b.Property(x => x.ProgressStage).HasMaxLength(80).IsRequired().HasDefaultValue("Queued");
        b.Property(x => x.ProgressMessage).HasMaxLength(300);
        b.HasOne<TniApplication>().WithMany().HasForeignKey(x => x.ApplicationId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => x.IdempotencyKey).IsUnique();
        b.HasIndex(x => new { x.Status, x.NextAttemptAtUtc, x.LeaseExpiresAtUtc, x.CreatedAtUtc });
    }
}
