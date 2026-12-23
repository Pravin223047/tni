using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TNI.Domain.Entities;

namespace TNI.Infrastructure.Persistence.Configurations;

public sealed class TniApplicationWorkflowEventConfiguration : IEntityTypeConfiguration<TniApplicationWorkflowEvent>
{
    public void Configure(EntityTypeBuilder<TniApplicationWorkflowEvent> b)
    {
        b.ToTable("TniApplicationWorkflowEvents"); b.HasKey(x => x.Id);
        b.Property(x => x.EventType).HasMaxLength(80).IsRequired();
        b.Property(x => x.FromStatus).HasMaxLength(40);
        b.Property(x => x.ToStatus).HasMaxLength(40).IsRequired();
        b.Property(x => x.ActorRole).HasMaxLength(80).IsRequired();
        b.Property(x => x.Remarks).HasMaxLength(2000);
        b.Property(x => x.CorrelationId).HasMaxLength(100);
        b.HasIndex(x => new { x.ApplicationId, x.OccurredAtUtc });
        b.HasIndex(x => x.ActorUserId);
    }
}
public sealed class TniDecisionIdempotencyConfiguration : IEntityTypeConfiguration<TniDecisionIdempotency>
{
    public void Configure(EntityTypeBuilder<TniDecisionIdempotency> b)
    {
        b.ToTable("TniDecisionIdempotencies"); b.HasKey(x => x.Id);
        b.Property(x => x.RequestHash).HasMaxLength(64).IsRequired();
        b.Property(x => x.ResponseJson).HasMaxLength(4000).IsRequired();
        b.HasIndex(x => new { x.ApplicationId, x.IdempotencyKey }).IsUnique();
    }
}
public sealed class TniFinalDecisionJobConfiguration : IEntityTypeConfiguration<TniFinalDecisionJob>
{
    public void Configure(EntityTypeBuilder<TniFinalDecisionJob> b)
    {
        b.ToTable("TniFinalDecisionJobs"); b.HasKey(x => x.Id);
        b.Property(x => x.DecisionType).HasMaxLength(40).IsRequired();
        b.Property(x => x.Status).HasMaxLength(30).IsRequired();
        b.Property(x => x.LastErrorCode).HasMaxLength(80);
        b.Property(x => x.MessageId).HasMaxLength(200).IsRequired();
        b.HasIndex(x => new { x.Status, x.NextAttemptAtUtc, x.CreatedAtUtc });
        b.HasIndex(x => new { x.ApplicationId, x.CreatedAtUtc });
    }
}
