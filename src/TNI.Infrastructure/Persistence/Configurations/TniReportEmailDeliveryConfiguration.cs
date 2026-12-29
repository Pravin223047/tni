using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TNI.Domain.Entities;
using TNI.Infrastructure.Identity;

namespace TNI.Infrastructure.Persistence.Configurations;

public sealed class TniReportEmailDeliveryConfiguration : IEntityTypeConfiguration<TniReportEmailDelivery>
{
    public void Configure(EntityTypeBuilder<TniReportEmailDelivery> builder)
    {
        builder.ToTable("TniReportEmailDeliveries");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.RecipientEmail).HasMaxLength(256).IsRequired();
        builder.Property(x => x.ReportType).IsRequired();
        builder.Property(x => x.Status).IsRequired();
        builder.Property(x => x.AttemptCount).IsRequired();
        builder.Property(x => x.MessageId).HasMaxLength(180).IsRequired();
        builder.Property(x => x.LastErrorCode).HasMaxLength(80);
        builder.Property(x => x.CreatedAtUtc).IsRequired();
        builder.Property(x => x.UpdatedAtUtc).IsRequired();
        builder.HasOne<TniApplicationReport>().WithMany().HasForeignKey(x => x.ReportId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.RecipientUserId).OnDelete(DeleteBehavior.Restrict).IsRequired(false);
        builder.HasIndex(x => new { x.ReportId, x.RecipientEmail, x.RecipientUserId }).IsUnique()
            .HasFilter("[RecipientUserId] IS NOT NULL");
        builder.HasIndex(x => new { x.Status, x.UpdatedAtUtc });
    }
}
