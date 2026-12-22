using Microsoft.EntityFrameworkCore;

using Microsoft.EntityFrameworkCore.Metadata.Builders;

using TNI.Domain.Entities;

using TNI.Infrastructure.Identity;

namespace TNI.Infrastructure.Persistence.Configurations;

public class TniApplicationConfiguration

    : IEntityTypeConfiguration<TniApplication>

{

    public void Configure(EntityTypeBuilder<TniApplication> builder)

    {

        builder.ToTable("TniApplications");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)

            .ValueGeneratedNever();

        builder.Property(x => x.EmployeeId)

            .IsRequired()

            .HasMaxLength(50);

        builder.Property(x => x.ApplicationNumber)

            .IsRequired()

            .HasMaxLength(50);

        builder.Property(x => x.RequestFingerprint).HasMaxLength(64);
        builder.HasIndex(x => new { x.EmployeeUserId, x.IdempotencyKey })
            .IsUnique().HasFilter("[IdempotencyKey] IS NOT NULL");

        builder.Property(x => x.Status)

            .HasConversion<int>()

            .IsRequired();

        // Certification details

        builder.Property(x => x.CertificationName)

            .IsRequired()

            .HasMaxLength(200);

        builder.Property(x => x.Provider)

            .IsRequired()

            .HasMaxLength(150);

        builder.Property(x => x.ExamCode)

            .IsRequired()

            .HasMaxLength(100);

        builder.Property(x => x.Category)

            .IsRequired()

            .HasMaxLength(100);

        builder.Property(x => x.Result)

            .IsRequired()

            .HasMaxLength(50);

        // Sponsorship details

        builder.Property(x => x.ApprovedAmount)

            .HasPrecision(18, 2);

        builder.Property(x => x.ApprovalReference)

            .IsRequired()

            .HasMaxLength(100);

        builder.Property(x => x.SponsorshipNotes)
            .HasColumnName("ScholarshipNotes") // Legacy physical column retained for data/API compatibility.
            .HasMaxLength(2000);

        // Payment details

        builder.Property(x => x.OriginalExamFee)

            .HasPrecision(18, 2);

        builder.Property(x => x.DiscountAmount)

            .HasPrecision(18, 2);

        builder.Property(x => x.TaxAmount)

            .HasPrecision(18, 2);

        builder.Property(x => x.ActualAmountPaid)

            .HasPrecision(18, 2);

        builder.Property(x => x.PaymentNotes)

            .HasMaxLength(2000);

        // Review details

        builder.Property(x => x.ReviewerComments)

            .HasMaxLength(2000);

        builder.Property(x => x.HrApprovedAmount).HasPrecision(18, 2);
        builder.Property(x => x.RowVersion).IsRowVersion().IsConcurrencyToken();
        builder.Property(x => x.RejectionDisposition).HasConversion<int?>();

        // Audit dates

        builder.Property(x => x.CreatedAt)

            .IsRequired();

        builder.Property(x => x.UpdatedAt)

            .IsRequired();

        // Application number must be unique

        builder.HasIndex(x => x.ApplicationNumber)

            .IsUnique();

        // Employee application lookup

        builder.HasIndex(x => x.EmployeeUserId);

        // Status filtering

        builder.HasIndex(x => x.Status);

        // One application can have multiple documents.

        builder.HasMany(x => x.Documents)

            .WithOne()

            .HasForeignKey(x => x.ApplicationId)

            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ApplicationUser>()

            .WithMany()

            .HasForeignKey(x => x.EmployeeUserId)

            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ApplicationUser>()

            .WithMany()

            .HasForeignKey(x => x.ReviewedBy)

            .OnDelete(DeleteBehavior.Restrict);

    }

}
 