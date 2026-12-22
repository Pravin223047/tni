using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using TNI.Infrastructure.Persistence.Context;

#nullable disable
namespace TNI.Infrastructure.Persistence.Migrations;

[DbContext(typeof(TNIIntelligenceDbContext))]
[Migration("20261223100000_AddTniApplicationProcessingJobs")]
partial class AddTniApplicationProcessingJobs
{
        protected override void BuildTargetModel(ModelBuilder modelBuilder)
        {
#pragma warning disable 612, 618
            modelBuilder
                .HasAnnotation("ProductVersion", "9.0.0")
                .HasAnnotation("Relational:MaxIdentifierLength", 128);

            SqlServerModelBuilderExtensions.UseIdentityColumns(modelBuilder);

            modelBuilder.Entity("Microsoft.AspNetCore.Identity.IdentityRole<System.Guid>", b =>
                {
                    b.Property<Guid>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("uniqueidentifier");

                    b.Property<string>("ConcurrencyStamp")
                        .IsConcurrencyToken()
                        .HasColumnType("nvarchar(max)");

                    b.Property<string>("Name")
                        .HasMaxLength(256)
                        .HasColumnType("nvarchar(256)");

                    b.Property<string>("NormalizedName")
                        .HasMaxLength(256)
                        .HasColumnType("nvarchar(256)");

                    b.HasKey("Id");

                    b.HasIndex("NormalizedName")
                        .IsUnique()
                        .HasDatabaseName("RoleNameIndex")
                        .HasFilter("[NormalizedName] IS NOT NULL");

                    b.ToTable("AspNetRoles", (string)null);
                });

            modelBuilder.Entity("Microsoft.AspNetCore.Identity.IdentityRoleClaim<System.Guid>", b =>
                {
                    b.Property<int>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("int");

                    SqlServerPropertyBuilderExtensions.UseIdentityColumn(b.Property<int>("Id"));

                    b.Property<string>("ClaimType")
                        .HasColumnType("nvarchar(max)");

                    b.Property<string>("ClaimValue")
                        .HasColumnType("nvarchar(max)");

                    b.Property<Guid>("RoleId")
                        .HasColumnType("uniqueidentifier");

                    b.HasKey("Id");

                    b.HasIndex("RoleId");

                    b.ToTable("AspNetRoleClaims", (string)null);
                });

            modelBuilder.Entity("Microsoft.AspNetCore.Identity.IdentityUserClaim<System.Guid>", b =>
                {
                    b.Property<int>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("int");

                    SqlServerPropertyBuilderExtensions.UseIdentityColumn(b.Property<int>("Id"));

                    b.Property<string>("ClaimType")
                        .HasColumnType("nvarchar(max)");

                    b.Property<string>("ClaimValue")
                        .HasColumnType("nvarchar(max)");

                    b.Property<Guid>("UserId")
                        .HasColumnType("uniqueidentifier");

                    b.HasKey("Id");

                    b.HasIndex("UserId");

                    b.ToTable("AspNetUserClaims", (string)null);
                });

            modelBuilder.Entity("Microsoft.AspNetCore.Identity.IdentityUserLogin<System.Guid>", b =>
                {
                    b.Property<string>("LoginProvider")
                        .HasColumnType("nvarchar(450)");

                    b.Property<string>("ProviderKey")
                        .HasColumnType("nvarchar(450)");

                    b.Property<string>("ProviderDisplayName")
                        .HasColumnType("nvarchar(max)");

                    b.Property<Guid>("UserId")
                        .HasColumnType("uniqueidentifier");

                    b.HasKey("LoginProvider", "ProviderKey");

                    b.HasIndex("UserId");

                    b.ToTable("AspNetUserLogins", (string)null);
                });

            modelBuilder.Entity("Microsoft.AspNetCore.Identity.IdentityUserRole<System.Guid>", b =>
                {
                    b.Property<Guid>("UserId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<Guid>("RoleId")
                        .HasColumnType("uniqueidentifier");

                    b.HasKey("UserId", "RoleId");

                    b.HasIndex("RoleId");

                    b.ToTable("AspNetUserRoles", (string)null);
                });

            modelBuilder.Entity("Microsoft.AspNetCore.Identity.IdentityUserToken<System.Guid>", b =>
                {
                    b.Property<Guid>("UserId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<string>("LoginProvider")
                        .HasColumnType("nvarchar(450)");

                    b.Property<string>("Name")
                        .HasColumnType("nvarchar(450)");

                    b.Property<string>("Value")
                        .HasColumnType("nvarchar(max)");

                    b.HasKey("UserId", "LoginProvider", "Name");

                    b.ToTable("AspNetUserTokens", (string)null);
                });

            modelBuilder.Entity("TNI.Domain.Entities.TniApplicationWorkflowEvent", b =>
                {
                    b.Property<Guid>("Id").HasColumnType("uniqueidentifier");
                    b.Property<Guid>("ApplicationId").HasColumnType("uniqueidentifier");
                    b.Property<string>("EventType").IsRequired().HasMaxLength(80).HasColumnType("nvarchar(80)");
                    b.Property<string>("FromStatus").IsRequired().HasMaxLength(40).HasColumnType("nvarchar(40)");
                    b.Property<string>("ToStatus").IsRequired().HasMaxLength(40).HasColumnType("nvarchar(40)");
                    b.Property<Guid?>("ActorUserId").HasColumnType("uniqueidentifier");
                    b.Property<string>("ActorRole").IsRequired().HasMaxLength(80).HasColumnType("nvarchar(80)");
                    b.Property<string>("Remarks").HasMaxLength(2000).HasColumnType("nvarchar(2000)");
                    b.Property<string>("CorrelationId").IsRequired().HasMaxLength(100).HasColumnType("nvarchar(100)");
                    b.Property<DateTime>("OccurredAtUtc").HasColumnType("datetime2");
                    b.HasKey("Id");
                    b.HasIndex("ActorUserId");
                    b.HasIndex("ApplicationId", "OccurredAtUtc");
                    b.ToTable("TniApplicationWorkflowEvents");
                });
            modelBuilder.Entity("TNI.Domain.Entities.TniDecisionIdempotency", b =>
                {
                    b.Property<Guid>("Id").HasColumnType("uniqueidentifier");
                    b.Property<Guid>("ApplicationId").HasColumnType("uniqueidentifier");
                    b.Property<Guid>("IdempotencyKey").HasColumnType("uniqueidentifier");
                    b.Property<string>("RequestHash").IsRequired().HasMaxLength(64).HasColumnType("nvarchar(64)");
                    b.Property<int>("HttpStatusCode").HasColumnType("int");
                    b.Property<string>("ResponseJson").IsRequired().HasMaxLength(4000).HasColumnType("nvarchar(4000)");
                    b.Property<DateTime>("CreatedAtUtc").HasColumnType("datetime2");
                    b.HasKey("Id");
                    b.HasIndex("ApplicationId", "IdempotencyKey").IsUnique();
                    b.ToTable("TniDecisionIdempotencies");
                });
            modelBuilder.Entity("TNI.Domain.Entities.TniFinalDecisionJob", b =>
                {
                    b.Property<Guid>("Id").HasColumnType("uniqueidentifier");
                    b.Property<Guid>("ApplicationId").HasColumnType("uniqueidentifier");
                    b.Property<string>("DecisionType").IsRequired().HasMaxLength(40).HasColumnType("nvarchar(40)");
                    b.Property<string>("Status").IsRequired().HasMaxLength(30).HasColumnType("nvarchar(30)");
                    b.Property<int>("AttemptCount").HasColumnType("int");
                    b.Property<DateTime>("CreatedAtUtc").HasColumnType("datetime2");
                    b.Property<DateTime?>("CompletedAtUtc").HasColumnType("datetime2");
                    b.HasKey("Id");
                    b.HasIndex("ApplicationId", "CreatedAtUtc");
                    b.ToTable("TniFinalDecisionJobs");
                });

            modelBuilder.Entity("TNI.Domain.Entities.TniApplication", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uniqueidentifier");

                    b.Property<decimal>("ActualAmountPaid")
                        .HasPrecision(18, 2)
                        .HasColumnType("decimal(18,2)");

                    b.Property<string>("ApplicationNumber")
                        .IsRequired()
                        .HasMaxLength(50)
                        .HasColumnType("nvarchar(50)");

                    b.Property<DateTime>("ApprovalDate")
                        .HasColumnType("datetime2");

                    b.Property<string>("ApprovalReference")
                        .IsRequired()
                        .HasMaxLength(100)
                        .HasColumnType("nvarchar(100)");

                    b.Property<decimal>("ApprovedAmount")
                        .HasPrecision(18, 2)
                        .HasColumnType("decimal(18,2)");

                    b.Property<string>("Category")
                        .IsRequired()
                        .HasMaxLength(100)
                        .HasColumnType("nvarchar(100)");

                    b.Property<string>("CertificationName")
                        .IsRequired()
                        .HasMaxLength(200)
                        .HasColumnType("nvarchar(200)");

                    b.Property<DateTime>("CreatedAt")
                        .HasColumnType("datetime2");

                    b.Property<decimal>("DiscountAmount")
                        .HasPrecision(18, 2)
                        .HasColumnType("decimal(18,2)");

                    b.Property<string>("EmployeeId")
                        .IsRequired()
                        .HasMaxLength(50)
                        .HasColumnType("nvarchar(50)");

                    b.Property<Guid>("EmployeeUserId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<Guid?>("IdempotencyKey").HasColumnType("uniqueidentifier");
                    b.Property<string>("RequestFingerprint").HasMaxLength(64).HasColumnType("nvarchar(64)");

                    b.Property<string>("ExamCode")
                        .IsRequired()
                        .HasMaxLength(100)
                        .HasColumnType("nvarchar(100)");

                    b.Property<DateTime>("ExamDate")
                        .HasColumnType("datetime2");

                    b.Property<decimal>("OriginalExamFee")
                        .HasPrecision(18, 2)
                        .HasColumnType("decimal(18,2)");

                    b.Property<string>("PaymentNotes")
                        .HasMaxLength(2000)
                        .HasColumnType("nvarchar(2000)");

                    b.Property<string>("Provider")
                        .IsRequired()
                        .HasMaxLength(150)
                        .HasColumnType("nvarchar(150)");

                    b.Property<string>("Result")
                        .IsRequired()
                        .HasMaxLength(50)
                        .HasColumnType("nvarchar(50)");

                    b.Property<DateTime?>("ReviewedAt")
                        .HasColumnType("datetime2");

                    b.Property<Guid?>("ReviewedBy")
                        .HasColumnType("uniqueidentifier");

                    b.Property<decimal?>("HrApprovedAmount")
                        .HasPrecision(18, 2)
                        .HasColumnType("decimal(18,2)");

                    b.Property<int?>("RejectionDisposition")
                        .HasColumnType("int");

                    b.Property<byte[]>("RowVersion")
                        .IsConcurrencyToken()
                        .ValueGeneratedOnAddOrUpdate()
                        .HasColumnType("rowversion");

                    b.Property<string>("ReviewerComments")
                        .HasMaxLength(2000)
                        .HasColumnType("nvarchar(2000)");

                    b.Property<string>("ScholarshipNotes")
                        .HasMaxLength(2000)
                        .HasColumnType("nvarchar(2000)");

                    b.Property<int>("Status")
                        .HasColumnType("int");

                    b.Property<decimal>("TaxAmount")
                        .HasPrecision(18, 2)
                        .HasColumnType("decimal(18,2)");

                    b.Property<DateTime>("UpdatedAt")
                        .HasColumnType("datetime2");

                    b.HasKey("Id");

                    b.HasIndex("ApplicationNumber")
                        .IsUnique();

                    b.HasIndex("EmployeeUserId");
                    b.HasIndex("EmployeeUserId", "IdempotencyKey").IsUnique().HasFilter("[IdempotencyKey] IS NOT NULL");

                    b.HasIndex("ReviewedBy");

                    b.HasIndex("Status");

                    b.ToTable("TniApplications", (string)null);
                });

            modelBuilder.Entity("TNI.Domain.Entities.TniApplicationAssessment", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uniqueidentifier");

                    b.Property<Guid>("ApplicationId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<DateTime>("AssessedAt")
                        .HasColumnType("datetime2");

                    b.Property<string>("AssessmentJson")
                        .IsRequired()
                        .HasColumnType("nvarchar(max)");

                    b.Property<string>("EvidenceFingerprint")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("nvarchar(64)");

                    b.Property<string>("ExtractionReferencesJson")
                        .IsRequired()
                        .HasColumnType("nvarchar(max)");

                    b.Property<string>("PolicyVersion")
                        .IsRequired()
                        .HasMaxLength(50)
                        .HasColumnType("nvarchar(50)");

                    b.HasKey("Id");

                    b.HasIndex("ApplicationId", "AssessedAt");

                    b.HasIndex("ApplicationId", "EvidenceFingerprint", "PolicyVersion")
                        .IsUnique();

                    b.ToTable("TniApplicationAssessments", (string)null);
                });

            modelBuilder.Entity("TNI.Domain.Entities.TniApplicationDocument", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uniqueidentifier");

                    b.Property<Guid>("ApplicationId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<string>("ContentType")
                        .IsRequired()
                        .HasMaxLength(150)
                        .HasColumnType("nvarchar(150)");

                    b.Property<int>("DocumentType")
                        .HasColumnType("int");

                    b.Property<long>("FileSizeBytes")
                        .HasColumnType("bigint");

                    b.Property<bool>("IsCurrent")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("bit")
                        .HasDefaultValue(true);

                    b.Property<bool>("IsPendingReplacement")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("bit")
                        .HasDefaultValue(false);

                    b.Property<Guid?>("AnalysisLeaseId").HasColumnType("uniqueidentifier");
                    b.Property<DateTime?>("AnalysisLeaseExpiresAtUtc").HasColumnType("datetime2");

                    b.Property<DateTime?>("LastFailureAt")
                        .HasColumnType("datetime2");

                    b.Property<string>("LastFailureReason")
                        .HasMaxLength(2000)
                        .HasColumnType("nvarchar(2000)");

                    b.Property<DateTime?>("NextRetryAt")
                        .HasColumnType("datetime2");

                    b.Property<string>("OriginalFileName")
                        .IsRequired()
                        .HasMaxLength(255)
                        .HasColumnType("nvarchar(255)");

                    b.Property<int>("ProcessingAttemptCount")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("int")
                        .HasDefaultValue(0);

                    b.Property<DateTime?>("ProcessingHeartbeatAt")
                        .HasColumnType("datetime2");

                    b.Property<DateTime?>("ProcessingStartedAt")
                        .HasColumnType("datetime2");

                    b.Property<Guid?>("ReplacedByDocumentId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<string>("Sha256Hash")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("nvarchar(64)");

                    b.Property<string>("StorageKey")
                        .IsRequired()
                        .HasMaxLength(500)
                        .HasColumnType("nvarchar(500)");

                    b.Property<DateTime?>("SupersededAt")
                        .HasColumnType("datetime2");

                    b.Property<DateTime>("UpdatedAt")
                        .HasColumnType("datetime2");

                    b.Property<DateTime>("UploadedAt")
                        .HasColumnType("datetime2");

                    b.Property<Guid>("UploadedByUserId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<string>("VerificationNotes")
                        .HasMaxLength(2000)
                        .HasColumnType("nvarchar(2000)");

                    b.Property<int>("VerificationStatus")
                        .HasColumnType("int");

                    b.Property<DateTime?>("VerifiedAt")
                        .HasColumnType("datetime2");

                    b.Property<int>("VersionNumber")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("int")
                        .HasDefaultValue(1);

                    b.HasKey("Id");

                    b.HasIndex("ApplicationId");

                    b.HasIndex("UploadedByUserId");

                    b.HasIndex("VerificationStatus");

                    b.HasIndex("ApplicationId", "DocumentType")
                        .IsUnique()
                        .HasFilter("[IsCurrent] = 1");

                    b.HasIndex("VerificationStatus", "NextRetryAt");

                    b.HasIndex("ApplicationId", "DocumentType", "VersionNumber")
                        .IsUnique();

                    b.ToTable("TniApplicationDocuments", (string)null);
                });

            modelBuilder.Entity("TNI.Domain.Entities.TniApplicationReport", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uniqueidentifier");

                    b.Property<Guid>("ApplicationId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<Guid>("AssessmentId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<long>("FileSizeBytes")
                        .HasColumnType("bigint");

                    b.Property<DateTime>("GeneratedAt")
                        .HasColumnType("datetime2");

                    b.Property<int>("ReportType")
                        .HasColumnType("int");

                    b.Property<string>("Sha256Hash")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("nvarchar(64)");

                    b.Property<string>("StorageKey")
                        .IsRequired()
                        .HasMaxLength(200)
                        .HasColumnType("nvarchar(200)");

                    b.HasKey("Id");

                    b.HasIndex("AssessmentId");

                    b.HasIndex("ApplicationId", "GeneratedAt");

                    b.ToTable("TniApplicationReports", (string)null);
                });

            modelBuilder.Entity("TNI.Domain.Entities.TniDocumentExtraction", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uniqueidentifier");

                    b.Property<DateTime>("AnalyzedAt")
                        .HasColumnType("datetime2");

                    b.Property<string>("Content")
                        .IsRequired()
                        .HasColumnType("nvarchar(max)");

                    b.Property<Guid>("DocumentId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<string>("FieldsJson")
                        .IsRequired()
                        .HasColumnType("nvarchar(max)");

                    b.Property<string>("ModelId")
                        .IsRequired()
                        .HasMaxLength(100)
                        .HasColumnType("nvarchar(100)");

                    b.Property<string>("PagesJson")
                        .IsRequired()
                        .HasColumnType("nvarchar(max)");

                    b.Property<string>("TablesJson")
                        .IsRequired()
                        .HasColumnType("nvarchar(max)");

                    b.HasKey("Id");

                    b.HasIndex("DocumentId");

                    b.HasIndex("DocumentId", "AnalyzedAt");

                    b.ToTable("TniDocumentExtractions", (string)null);
                });

            modelBuilder.Entity("TNI.Domain.Entities.TniNormalizedDocumentExtraction", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uniqueidentifier");

                    b.Property<string>("DocumentType")
                        .IsRequired()
                        .HasMaxLength(100)
                        .HasColumnType("nvarchar(100)");

                    b.Property<Guid>("ExtractionId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<string>("MissingFieldsJson")
                        .IsRequired()
                        .HasColumnType("nvarchar(max)");

                    b.Property<DateTime>("NormalizedAt")
                        .HasColumnType("datetime2");

                    b.Property<string>("NormalizedDataJson")
                        .IsRequired()
                        .HasColumnType("nvarchar(max)");

                    b.Property<double?>("OverallConfidence")
                        .HasColumnType("float");

                    b.HasKey("Id");

                    b.HasIndex("ExtractionId")
                        .IsUnique();

                    b.HasIndex("NormalizedAt");

                    b.ToTable("TniNormalizedDocumentExtractions", (string)null);
                });

            modelBuilder.Entity("TNI.Domain.Entities.TniApplicationProcessingJob", b =>
                {
                    b.Property<Guid>("Id").HasColumnType("uniqueidentifier");
                    b.Property<Guid>("ApplicationId").HasColumnType("uniqueidentifier");
                    b.Property<int>("AttemptCount").HasColumnType("int");
                    b.Property<DateTime>("CreatedAtUtc").HasColumnType("datetime2");
                    b.Property<DateTime?>("CompletedAtUtc").HasColumnType("datetime2");
                    b.Property<string>("IdempotencyKey").IsRequired().HasMaxLength(120).HasColumnType("nvarchar(120)");
                    b.Property<string>("LastErrorCode").HasMaxLength(80).HasColumnType("nvarchar(80)");
                    b.Property<DateTime?>("LeaseExpiresAtUtc").HasColumnType("datetime2");
                    b.Property<Guid?>("LeaseToken").HasColumnType("uniqueidentifier");
                    b.Property<int>("MaxAttempts").HasColumnType("int");
                    b.Property<DateTime>("NextAttemptAtUtc").HasColumnType("datetime2");
                    b.Property<int>("Status").HasColumnType("int");
                    b.Property<DateTime>("UpdatedAtUtc").HasColumnType("datetime2");
                    b.HasKey("Id");
                    b.HasIndex("ApplicationId");
                    b.HasIndex("IdempotencyKey").IsUnique();
                    b.HasIndex("Status", "NextAttemptAtUtc", "LeaseExpiresAtUtc", "CreatedAtUtc");
                    b.ToTable("TniApplicationProcessingJobs", (string)null);
                });

            modelBuilder.Entity("TNI.Domain.Entities.TniReportDispatchJob", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uniqueidentifier");

                    b.Property<Guid>("ApplicationId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<Guid>("AssessmentId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<int>("AttemptCount")
                        .HasColumnType("int");

                    b.Property<DateTime?>("CompletedAtUtc")
                        .HasColumnType("datetime2");

                    b.Property<DateTime>("CreatedAtUtc")
                        .HasColumnType("datetime2");

                    b.Property<string>("LastErrorCode")
                        .HasMaxLength(80)
                        .HasColumnType("nvarchar(80)");

                    b.Property<DateTime>("NextAttemptAtUtc")
                        .HasColumnType("datetime2");

                    b.Property<int>("Status")
                        .HasColumnType("int");

                    b.Property<DateTime>("UpdatedAtUtc")
                        .HasColumnType("datetime2");

                    b.HasKey("Id");

                    b.HasIndex("ApplicationId");

                    b.HasIndex("AssessmentId")
                        .IsUnique();

                    b.HasIndex("Status", "NextAttemptAtUtc", "UpdatedAtUtc");

                    b.ToTable("TniReportDispatchJobs", (string)null);
                });

            modelBuilder.Entity("TNI.Domain.Entities.TniReportEmailDelivery", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uniqueidentifier");

                    b.Property<int>("AttemptCount")
                        .HasColumnType("int");

                    b.Property<DateTime>("CreatedAtUtc")
                        .HasColumnType("datetime2");

                    b.Property<string>("LastErrorCode")
                        .HasMaxLength(80)
                        .HasColumnType("nvarchar(80)");

                    b.Property<string>("MessageId")
                        .IsRequired()
                        .HasMaxLength(180)
                        .HasColumnType("nvarchar(180)");

                    b.Property<string>("RecipientEmail")
                        .IsRequired()
                        .HasMaxLength(256)
                        .HasColumnType("nvarchar(256)");

                    b.Property<Guid?>("RecipientUserId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<Guid>("ReportId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<int>("ReportType")
                        .HasColumnType("int");

                    b.Property<DateTime?>("SentAtUtc")
                        .HasColumnType("datetime2");

                    b.Property<int>("Status")
                        .HasColumnType("int");

                    b.Property<DateTime>("UpdatedAtUtc")
                        .HasColumnType("datetime2");

                    b.HasKey("Id");

                    b.HasIndex("RecipientUserId");

                    b.HasIndex("Status", "UpdatedAtUtc");

                    b.HasIndex("ReportId", "RecipientEmail", "RecipientUserId")
                        .IsUnique()
                        .HasFilter("[RecipientUserId] IS NOT NULL");

                    b.ToTable("TniReportEmailDeliveries", (string)null);
                });

            modelBuilder.Entity("TNI.Domain.Entities.TniReportGeneration", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uniqueidentifier");

                    b.Property<Guid>("ApplicationId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<Guid>("AssessmentId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<int>("AttemptCount")
                        .HasColumnType("int");

                    b.Property<DateTime?>("CompletedAtUtc")
                        .HasColumnType("datetime2");

                    b.Property<DateTime>("CreatedAtUtc")
                        .HasColumnType("datetime2");

                    b.Property<string>("LastErrorCode")
                        .HasMaxLength(80)
                        .HasColumnType("nvarchar(80)");

                    b.Property<int>("ReportType")
                        .HasColumnType("int");

                    b.Property<int>("Status")
                        .HasColumnType("int");

                    b.Property<DateTime>("UpdatedAtUtc")
                        .HasColumnType("datetime2");

                    b.HasKey("Id");

                    b.HasIndex("ApplicationId");

                    b.HasIndex("AssessmentId", "ReportType")
                        .IsUnique();

                    b.HasIndex("Status", "UpdatedAtUtc");

                    b.ToTable("TniReportGenerations", (string)null);
                });

            modelBuilder.Entity("TNI.Domain.Entities.TniSemanticDocumentExtraction", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uniqueidentifier");

                    b.Property<DateTime>("AnalyzedAt")
                        .HasColumnType("datetime2");

                    b.Property<int>("DocumentType")
                        .HasColumnType("int");

                    b.Property<Guid>("ExtractionId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<string>("FieldsJson")
                        .IsRequired()
                        .HasColumnType("nvarchar(max)");

                    b.Property<string>("ModelId")
                        .IsRequired()
                        .HasMaxLength(150)
                        .HasColumnType("nvarchar(150)");

                    b.Property<double?>("OverallConfidence")
                        .HasColumnType("float");

                    b.Property<string>("ProviderName")
                        .IsRequired()
                        .HasMaxLength(100)
                        .HasColumnType("nvarchar(100)");

                    b.HasKey("Id");

                    b.HasIndex("ExtractionId");

                    b.HasIndex("ExtractionId", "AnalyzedAt");

                    b.ToTable("TniSemanticDocumentExtractions", (string)null);
                });

            modelBuilder.Entity("TNI.Infrastructure.Identity.ApplicationUser", b =>
                {
                    b.Property<Guid>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("uniqueidentifier");

                    b.Property<int>("AccessFailedCount")
                        .HasColumnType("int");

                    b.Property<string>("ConcurrencyStamp")
                        .IsConcurrencyToken()
                        .HasColumnType("nvarchar(max)");

                    b.Property<DateTime>("CreatedAt")
                        .HasColumnType("datetime2");

                    b.Property<string>("Email")
                        .HasMaxLength(256)
                        .HasColumnType("nvarchar(256)");

                    b.Property<bool>("EmailConfirmed")
                        .HasColumnType("bit");

                    b.Property<string>("EmployeeId")
                        .IsRequired()
                        .HasMaxLength(50)
                        .HasColumnType("nvarchar(50)");

                    b.Property<string>("FullName")
                        .IsRequired()
                        .HasMaxLength(150)
                        .HasColumnType("nvarchar(150)");

                    b.Property<bool>("IsCompanyEmailVerified")
                        .HasColumnType("bit");

                    b.Property<bool>("LockoutEnabled")
                        .HasColumnType("bit");

                    b.Property<DateTimeOffset?>("LockoutEnd")
                        .HasColumnType("datetimeoffset");

                    b.Property<string>("NormalizedEmail")
                        .HasMaxLength(256)
                        .HasColumnType("nvarchar(256)");

                    b.Property<string>("NormalizedUserName")
                        .HasMaxLength(256)
                        .HasColumnType("nvarchar(256)");

                    b.Property<string>("PasswordHash")
                        .HasColumnType("nvarchar(max)");

                    b.Property<string>("PhoneNumber")
                        .HasColumnType("nvarchar(max)");

                    b.Property<bool>("PhoneNumberConfirmed")
                        .HasColumnType("bit");

                    b.Property<string>("SecurityStamp")
                        .HasColumnType("nvarchar(max)");

                    b.Property<bool>("TwoFactorEnabled")
                        .HasColumnType("bit");

                    b.Property<string>("UserName")
                        .HasMaxLength(256)
                        .HasColumnType("nvarchar(256)");

                    b.HasKey("Id");

                    b.HasIndex("EmployeeId")
                        .IsUnique()
                        .HasFilter("[EmployeeId] IS NOT NULL AND [EmployeeId] <> ''");

                    b.HasIndex("NormalizedEmail")
                        .HasDatabaseName("EmailIndex");

                    b.HasIndex("NormalizedUserName")
                        .IsUnique()
                        .HasDatabaseName("UserNameIndex")
                        .HasFilter("[NormalizedUserName] IS NOT NULL");

                    b.ToTable("AspNetUsers", (string)null);
                });

            modelBuilder.Entity("Microsoft.AspNetCore.Identity.IdentityRoleClaim<System.Guid>", b =>
                {
                    b.HasOne("Microsoft.AspNetCore.Identity.IdentityRole<System.Guid>", null)
                        .WithMany()
                        .HasForeignKey("RoleId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired();
                });

            modelBuilder.Entity("Microsoft.AspNetCore.Identity.IdentityUserClaim<System.Guid>", b =>
                {
                    b.HasOne("TNI.Infrastructure.Identity.ApplicationUser", null)
                        .WithMany()
                        .HasForeignKey("UserId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired();
                });

            modelBuilder.Entity("Microsoft.AspNetCore.Identity.IdentityUserLogin<System.Guid>", b =>
                {
                    b.HasOne("TNI.Infrastructure.Identity.ApplicationUser", null)
                        .WithMany()
                        .HasForeignKey("UserId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired();
                });

            modelBuilder.Entity("Microsoft.AspNetCore.Identity.IdentityUserRole<System.Guid>", b =>
                {
                    b.HasOne("Microsoft.AspNetCore.Identity.IdentityRole<System.Guid>", null)
                        .WithMany()
                        .HasForeignKey("RoleId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired();

                    b.HasOne("TNI.Infrastructure.Identity.ApplicationUser", null)
                        .WithMany()
                        .HasForeignKey("UserId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired();
                });

            modelBuilder.Entity("Microsoft.AspNetCore.Identity.IdentityUserToken<System.Guid>", b =>
                {
                    b.HasOne("TNI.Infrastructure.Identity.ApplicationUser", null)
                        .WithMany()
                        .HasForeignKey("UserId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired();
                });

            modelBuilder.Entity("TNI.Domain.Entities.TniApplicationWorkflowEvent", b =>
                {
                    b.Property<Guid>("Id").HasColumnType("uniqueidentifier");
                    b.Property<Guid>("ApplicationId").HasColumnType("uniqueidentifier");
                    b.Property<string>("EventType").IsRequired().HasMaxLength(80).HasColumnType("nvarchar(80)");
                    b.Property<string>("FromStatus").IsRequired().HasMaxLength(40).HasColumnType("nvarchar(40)");
                    b.Property<string>("ToStatus").IsRequired().HasMaxLength(40).HasColumnType("nvarchar(40)");
                    b.Property<Guid?>("ActorUserId").HasColumnType("uniqueidentifier");
                    b.Property<string>("ActorRole").IsRequired().HasMaxLength(80).HasColumnType("nvarchar(80)");
                    b.Property<string>("Remarks").HasMaxLength(2000).HasColumnType("nvarchar(2000)");
                    b.Property<string>("CorrelationId").IsRequired().HasMaxLength(100).HasColumnType("nvarchar(100)");
                    b.Property<DateTime>("OccurredAtUtc").HasColumnType("datetime2");
                    b.HasKey("Id");
                    b.HasIndex("ActorUserId");
                    b.HasIndex("ApplicationId", "OccurredAtUtc");
                    b.ToTable("TniApplicationWorkflowEvents");
                });
            modelBuilder.Entity("TNI.Domain.Entities.TniDecisionIdempotency", b =>
                {
                    b.Property<Guid>("Id").HasColumnType("uniqueidentifier");
                    b.Property<Guid>("ApplicationId").HasColumnType("uniqueidentifier");
                    b.Property<Guid>("IdempotencyKey").HasColumnType("uniqueidentifier");
                    b.Property<string>("RequestHash").IsRequired().HasMaxLength(64).HasColumnType("nvarchar(64)");
                    b.Property<int>("HttpStatusCode").HasColumnType("int");
                    b.Property<string>("ResponseJson").IsRequired().HasMaxLength(4000).HasColumnType("nvarchar(4000)");
                    b.Property<DateTime>("CreatedAtUtc").HasColumnType("datetime2");
                    b.HasKey("Id");
                    b.HasIndex("ApplicationId", "IdempotencyKey").IsUnique();
                    b.ToTable("TniDecisionIdempotencies");
                });
            modelBuilder.Entity("TNI.Domain.Entities.TniFinalDecisionJob", b =>
                {
                    b.Property<Guid>("Id").HasColumnType("uniqueidentifier");
                    b.Property<Guid>("ApplicationId").HasColumnType("uniqueidentifier");
                    b.Property<string>("DecisionType").IsRequired().HasMaxLength(40).HasColumnType("nvarchar(40)");
                    b.Property<string>("Status").IsRequired().HasMaxLength(30).HasColumnType("nvarchar(30)");
                    b.Property<int>("AttemptCount").HasColumnType("int");
                    b.Property<DateTime>("CreatedAtUtc").HasColumnType("datetime2");
                    b.Property<DateTime?>("CompletedAtUtc").HasColumnType("datetime2");
                    b.HasKey("Id");
                    b.HasIndex("ApplicationId", "CreatedAtUtc");
                    b.ToTable("TniFinalDecisionJobs");
                });

            modelBuilder.Entity("TNI.Domain.Entities.TniApplication", b =>
                {
                    b.HasOne("TNI.Infrastructure.Identity.ApplicationUser", null)
                        .WithMany()
                        .HasForeignKey("EmployeeUserId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();

                    b.HasOne("TNI.Infrastructure.Identity.ApplicationUser", null)
                        .WithMany()
                        .HasForeignKey("ReviewedBy")
                        .OnDelete(DeleteBehavior.Restrict);
                });

            modelBuilder.Entity("TNI.Domain.Entities.TniApplicationAssessment", b =>
                {
                    b.HasOne("TNI.Domain.Entities.TniApplication", null)
                        .WithMany()
                        .HasForeignKey("ApplicationId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();
                });

            modelBuilder.Entity("TNI.Domain.Entities.TniApplicationDocument", b =>
                {
                    b.HasOne("TNI.Domain.Entities.TniApplication", null)
                        .WithMany("Documents")
                        .HasForeignKey("ApplicationId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();

                    b.HasOne("TNI.Infrastructure.Identity.ApplicationUser", null)
                        .WithMany()
                        .HasForeignKey("UploadedByUserId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();
                });

            modelBuilder.Entity("TNI.Domain.Entities.TniApplicationReport", b =>
                {
                    b.HasOne("TNI.Domain.Entities.TniApplication", null)
                        .WithMany()
                        .HasForeignKey("ApplicationId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();

                    b.HasOne("TNI.Domain.Entities.TniApplicationAssessment", null)
                        .WithMany()
                        .HasForeignKey("AssessmentId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();
                });

            modelBuilder.Entity("TNI.Domain.Entities.TniDocumentExtraction", b =>
                {
                    b.HasOne("TNI.Domain.Entities.TniApplicationDocument", null)
                        .WithMany()
                        .HasForeignKey("DocumentId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();
                });

            modelBuilder.Entity("TNI.Domain.Entities.TniNormalizedDocumentExtraction", b =>
                {
                    b.HasOne("TNI.Domain.Entities.TniDocumentExtraction", null)
                        .WithMany()
                        .HasForeignKey("ExtractionId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();
                });

            modelBuilder.Entity("TNI.Domain.Entities.TniApplicationProcessingJob", b =>
                {
                    b.HasOne("TNI.Domain.Entities.TniApplication", null)
                        .WithMany().HasForeignKey("ApplicationId")
                        .OnDelete(DeleteBehavior.Restrict).IsRequired();
                });

            modelBuilder.Entity("TNI.Domain.Entities.TniReportDispatchJob", b =>
                {
                    b.HasOne("TNI.Domain.Entities.TniApplication", null)
                        .WithMany()
                        .HasForeignKey("ApplicationId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();

                    b.HasOne("TNI.Domain.Entities.TniApplicationAssessment", null)
                        .WithMany()
                        .HasForeignKey("AssessmentId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();
                });

            modelBuilder.Entity("TNI.Domain.Entities.TniReportEmailDelivery", b =>
                {
                    b.HasOne("TNI.Infrastructure.Identity.ApplicationUser", null)
                        .WithMany()
                        .HasForeignKey("RecipientUserId")
                        .OnDelete(DeleteBehavior.Restrict);

                    b.HasOne("TNI.Domain.Entities.TniApplicationReport", null)
                        .WithMany()
                        .HasForeignKey("ReportId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();
                });

            modelBuilder.Entity("TNI.Domain.Entities.TniReportGeneration", b =>
                {
                    b.HasOne("TNI.Domain.Entities.TniApplication", null)
                        .WithMany()
                        .HasForeignKey("ApplicationId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();

                    b.HasOne("TNI.Domain.Entities.TniApplicationAssessment", null)
                        .WithMany()
                        .HasForeignKey("AssessmentId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();
                });

            modelBuilder.Entity("TNI.Domain.Entities.TniSemanticDocumentExtraction", b =>
                {
                    b.HasOne("TNI.Domain.Entities.TniDocumentExtraction", null)
                        .WithMany()
                        .HasForeignKey("ExtractionId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();
                });

            modelBuilder.Entity("TNI.Domain.Entities.TniApplicationWorkflowEvent", b =>
                {
                    b.Property<Guid>("Id").HasColumnType("uniqueidentifier");
                    b.Property<Guid>("ApplicationId").HasColumnType("uniqueidentifier");
                    b.Property<string>("EventType").IsRequired().HasMaxLength(80).HasColumnType("nvarchar(80)");
                    b.Property<string>("FromStatus").IsRequired().HasMaxLength(40).HasColumnType("nvarchar(40)");
                    b.Property<string>("ToStatus").IsRequired().HasMaxLength(40).HasColumnType("nvarchar(40)");
                    b.Property<Guid?>("ActorUserId").HasColumnType("uniqueidentifier");
                    b.Property<string>("ActorRole").IsRequired().HasMaxLength(80).HasColumnType("nvarchar(80)");
                    b.Property<string>("Remarks").HasMaxLength(2000).HasColumnType("nvarchar(2000)");
                    b.Property<string>("CorrelationId").IsRequired().HasMaxLength(100).HasColumnType("nvarchar(100)");
                    b.Property<DateTime>("OccurredAtUtc").HasColumnType("datetime2");
                    b.HasKey("Id");
                    b.HasIndex("ActorUserId");
                    b.HasIndex("ApplicationId", "OccurredAtUtc");
                    b.ToTable("TniApplicationWorkflowEvents");
                });
            modelBuilder.Entity("TNI.Domain.Entities.TniDecisionIdempotency", b =>
                {
                    b.Property<Guid>("Id").HasColumnType("uniqueidentifier");
                    b.Property<Guid>("ApplicationId").HasColumnType("uniqueidentifier");
                    b.Property<Guid>("IdempotencyKey").HasColumnType("uniqueidentifier");
                    b.Property<string>("RequestHash").IsRequired().HasMaxLength(64).HasColumnType("nvarchar(64)");
                    b.Property<int>("HttpStatusCode").HasColumnType("int");
                    b.Property<string>("ResponseJson").IsRequired().HasMaxLength(4000).HasColumnType("nvarchar(4000)");
                    b.Property<DateTime>("CreatedAtUtc").HasColumnType("datetime2");
                    b.HasKey("Id");
                    b.HasIndex("ApplicationId", "IdempotencyKey").IsUnique();
                    b.ToTable("TniDecisionIdempotencies");
                });
            modelBuilder.Entity("TNI.Domain.Entities.TniFinalDecisionJob", b =>
                {
                    b.Property<Guid>("Id").HasColumnType("uniqueidentifier");
                    b.Property<Guid>("ApplicationId").HasColumnType("uniqueidentifier");
                    b.Property<string>("DecisionType").IsRequired().HasMaxLength(40).HasColumnType("nvarchar(40)");
                    b.Property<string>("Status").IsRequired().HasMaxLength(30).HasColumnType("nvarchar(30)");
                    b.Property<int>("AttemptCount").HasColumnType("int");
                    b.Property<DateTime>("CreatedAtUtc").HasColumnType("datetime2");
                    b.Property<DateTime?>("CompletedAtUtc").HasColumnType("datetime2");
                    b.HasKey("Id");
                    b.HasIndex("ApplicationId", "CreatedAtUtc");
                    b.ToTable("TniFinalDecisionJobs");
                });

            modelBuilder.Entity("TNI.Domain.Entities.TniApplication", b =>
                {
                    b.Navigation("Documents");
                });
#pragma warning restore 612, 618
        }
}
