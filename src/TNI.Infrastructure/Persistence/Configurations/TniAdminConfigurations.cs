using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TNI.Domain.Entities;

namespace TNI.Infrastructure.Persistence.Configurations;

public sealed class TniAdminSettingConfiguration : IEntityTypeConfiguration<TniAdminSetting>
{
    public void Configure(EntityTypeBuilder<TniAdminSetting> b)
    {
        b.ToTable("TniAdminSettings"); b.HasKey(x => x.Key);
        b.Property(x => x.Key).HasMaxLength(100);
        b.Property(x => x.Value).HasMaxLength(4000);
        b.Property(x => x.UpdatedByEmail).HasMaxLength(256);
    }
}
public sealed class TniAdminAuditLogConfiguration : IEntityTypeConfiguration<TniAdminAuditLog>
{
    public void Configure(EntityTypeBuilder<TniAdminAuditLog> b)
    {
        b.ToTable("TniAdminAuditLogs"); b.HasKey(x => x.Id);
        b.Property(x => x.Action).HasMaxLength(100);
        b.Property(x => x.Details).HasMaxLength(1000);
        b.Property(x => x.ActorEmail).HasMaxLength(256);
        b.HasIndex(x => x.OccurredAtUtc);
    }
}
public sealed class TniNotificationStateConfiguration : IEntityTypeConfiguration<TniNotificationState>
{
    public void Configure(EntityTypeBuilder<TniNotificationState> b)
    {
        b.ToTable("TniNotificationStates"); b.HasKey(x => x.Id);
        b.Property(x => x.NotificationKey).HasMaxLength(200);
        b.HasIndex(x => new { x.UserId, x.NotificationKey }).IsUnique();
    }
}
