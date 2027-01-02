using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using TNI.Domain.Entities;
using TNI.Infrastructure.Identity;

using TNI.Infrastructure.Persistence.Configurations;

namespace TNI.Infrastructure.Persistence.Context;

public class TNIIntelligenceDbContext
    : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>
{
    public TNIIntelligenceDbContext(
        DbContextOptions<TNIIntelligenceDbContext> options)
        : base(options) { }

    // TNI application tables
    public DbSet<TniApplication> TniApplications =>
        Set<TniApplication>();

    public DbSet<TniApplicationDocument> TniApplicationDocuments =>
        Set<TniApplicationDocument>();

    public DbSet<TniDocumentExtraction> TniDocumentExtractions =>
        Set<TniDocumentExtraction>();

    public DbSet<TniNormalizedDocumentExtraction> TniNormalizedDocumentExtractions =>
        Set<TniNormalizedDocumentExtraction>();

    public DbSet<TniSemanticDocumentExtraction> TniSemanticDocumentExtractions => Set<TniSemanticDocumentExtraction>();

    public DbSet<TniApplicationAssessment> TniApplicationAssessments =>
        Set<TniApplicationAssessment>();

    public DbSet<TniApplicationReport> TniApplicationReports =>
        Set<TniApplicationReport>();

    public DbSet<TniReportGeneration> TniReportGenerations => Set<TniReportGeneration>();

    public DbSet<TniReportEmailDelivery> TniReportEmailDeliveries => Set<TniReportEmailDelivery>();

    public DbSet<TniReportDispatchJob> TniReportDispatchJobs => Set<TniReportDispatchJob>();
    public DbSet<TniApplicationWorkflowEvent> TniApplicationWorkflowEvents => Set<TniApplicationWorkflowEvent>();
    public DbSet<TniDecisionIdempotency> TniDecisionIdempotencies => Set<TniDecisionIdempotency>();
    public DbSet<TniFinalDecisionJob> TniFinalDecisionJobs => Set<TniFinalDecisionJob>();
    public DbSet<TniApplicationProcessingJob> TniApplicationProcessingJobs => Set<TniApplicationProcessingJob>();
    public DbSet<TniAdminSetting> TniAdminSettings => Set<TniAdminSetting>();
    public DbSet<TniAdminAuditLog> TniAdminAuditLogs => Set<TniAdminAuditLog>();
    public DbSet<TniNotificationState> TniNotificationStates => Set<TniNotificationState>();
    public DbSet<TrainingApplication> TrainingApplications => Set<TrainingApplication>();
    public DbSet<TrainingParticipant> TrainingParticipants => Set<TrainingParticipant>();
    public DbSet<TrainingApplicationEvent> TrainingApplicationEvents => Set<TrainingApplicationEvent>();
    public DbSet<TniApprovalSignature> TniApprovalSignatures => Set<TniApprovalSignature>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        // Employee identity configuration
        builder.Entity<ApplicationUser>(entity =>
        {
            entity.Property(x => x.EmployeeId)
                .HasMaxLength(50);

            entity.Property(x => x.FullName)
                .HasMaxLength(150);

            entity.HasIndex(x => x.EmployeeId)
                .IsUnique()
                .HasFilter("[EmployeeId] IS NOT NULL AND [EmployeeId] <> ''");
        });

        // Apply all IEntityTypeConfiguration classes
        // from the Infrastructure assembly.
        builder.ApplyConfigurationsFromAssembly(
            typeof(TNIIntelligenceDbContext).Assembly);

        if (string.Equals(
                Database.ProviderName,
                "Microsoft.EntityFrameworkCore.Sqlite",
                StringComparison.Ordinal))
        {
            builder.Entity<TniApplication>()
                .Property(x => x.RowVersion)
                .ValueGeneratedNever();
            builder.Entity<TrainingApplication>()
                .Property(x => x.RowVersion)
                .ValueGeneratedNever();
        }
    }
}
