using System.Security.Cryptography;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using TNI.Application.Abstractions.Email;
using TNI.Application.Abstractions.Persistence;
using TNI.Application.Abstractions.Storage;
using TNI.Application.Abstractions.Reports;
using TNI.Application.Features.Reports.Models;
using TNI.Domain.Entities;
using TNI.Domain.Enums;
using TNI.Infrastructure.Persistence.Context;
using TNI.Infrastructure.Identity;
using TNI.Infrastructure.Persistence.Repositories;
using TNI.Infrastructure.Services.Email;

namespace TNI.Infrastructure.Tests.Email;

public sealed class ReportEmailDeliveryServiceTests
{
    [Fact]
    public async Task EmployeeReport_SendsOnlyToOwningEmployee_WithVerifiedPdfAttachment()
    {
        await using var fixture = await Fixture.CreateAsync();
        var bytes = "%PDF-synthetic-employee"u8.ToArray();
        var report = await fixture.AddReportAsync(TniReportType.Employee, bytes);
        fixture.Recipients.Employee = new ReportEmailRecipient(fixture.EmployeeUserId, "employee@example.test", true);
        fixture.Storage.Files[report.StorageKey] = bytes;

        await fixture.Service.SendReportsAsync(fixture.AssessmentId);

        var sent = Assert.Single(fixture.Sender.Messages);
        Assert.Equal("employee@example.test", sent.Recipient);
        Assert.Equal("tni-report-employee.pdf", sent.AttachmentFileName);
        Assert.Equal("application/pdf", sent.AttachmentContentType);
        Assert.Equal(bytes, sent.AttachmentBytes);
        Assert.Equal(Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(), sent.AttachmentSha256);
        Assert.Equal(TniReportType.Employee, sent.ReportType);
        Assert.Equal("Passed - Synthetic Certification (AZ-204)", sent.Subject);
        Assert.Contains("Learning &amp; Development team", sent.HtmlBody);
        Assert.Contains("Thanking you", sent.PlainTextBody);
        Assert.Contains("TNI Intelligence", sent.HtmlBody);
        Assert.Contains("align=\"right\"", sent.HtmlBody);
        Assert.Contains("cid:yash-logo", sent.HtmlBody);
    }

    [Fact]
    public async Task HrReport_SendsOnlyToConfiguredHrRecipient()
    {
        await using var fixture = await Fixture.CreateAsync("hr@example.test");
        var bytes = "%PDF-synthetic-hr"u8.ToArray();
        var report = await fixture.AddReportAsync(TniReportType.HR, bytes);
        fixture.Storage.Files[report.StorageKey] = bytes;

        await fixture.Service.SendReportsAsync(fixture.AssessmentId);

        var sent = Assert.Single(fixture.Sender.Messages);
        Assert.Equal("hr@example.test", sent.Recipient);
        Assert.Equal("tni-report-hr.pdf", sent.AttachmentFileName);
        Assert.Equal(TniReportType.HR, sent.ReportType);
        Assert.Contains("TNI Intelligence", sent.HtmlBody);
        Assert.Contains("align=\"right\"", sent.HtmlBody);
        Assert.Contains("cid:yash-logo", sent.HtmlBody);
        Assert.DoesNotContain(fixture.Sender.Messages, x => x.Recipient == "employee@example.test");
    }

    [Fact]
    public async Task RepeatedDelivery_DoesNotSendAgainAfterSentStateIsPersisted()
    {
        await using var fixture = await Fixture.CreateAsync();
        var bytes = "%PDF-employee"u8.ToArray();
        var report = await fixture.AddReportAsync(TniReportType.Employee, bytes);
        fixture.Recipients.Employee = new ReportEmailRecipient(fixture.EmployeeUserId, "employee@example.test", true);
        fixture.Storage.Files[report.StorageKey] = bytes;

        await fixture.Service.SendReportsAsync(fixture.AssessmentId);
        await fixture.Service.SendReportsAsync(fixture.AssessmentId);

        Assert.Single(fixture.Sender.Messages);
    }

    [Fact]
    public async Task SmtpFailure_MarksFailedAndRetryCanSend()
    {
        await using var fixture = await Fixture.CreateAsync();
        var bytes = "%PDF-employee"u8.ToArray();
        var report = await fixture.AddReportAsync(TniReportType.Employee, bytes);
        fixture.Recipients.Employee = new ReportEmailRecipient(fixture.EmployeeUserId, "employee@example.test", true);
        fixture.Storage.Files[report.StorageKey] = bytes;
        fixture.Sender.FailNext = true;

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => fixture.Service.SendReportsAsync(fixture.AssessmentId));
        Assert.Equal("SmtpOrDeliveryFailed", exception.Message);
        await fixture.Service.SendReportsAsync(fixture.AssessmentId);

        Assert.Single(fixture.Sender.Messages);
        var delivery = await fixture.Db.TniReportEmailDeliveries
            .AsNoTracking()
            .SingleAsync();
        Assert.Equal(TniReportEmailDeliveryStatus.Sent, delivery.Status);
        Assert.Equal(2, delivery.AttemptCount);
    }

    [Fact]
    public async Task SmtpAuthenticationDisconnect_IsReportedAsAuthenticationFailure()
    {
        await using var fixture = await Fixture.CreateAsync();
        var bytes = "%PDF-employee"u8.ToArray();
        var report = await fixture.AddReportAsync(TniReportType.Employee, bytes);
        fixture.Recipients.Employee = new ReportEmailRecipient(fixture.EmployeeUserId, "employee@example.test", true);
        fixture.Storage.Files[report.StorageKey] = bytes;
        fixture.Sender.FailWith = new InvalidOperationException(
            "SmtpAuthenticationFailed",
            new IOException("Synthetic SMTP server disconnect during authentication."));

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => fixture.Service.SendReportsAsync(fixture.AssessmentId));

        Assert.Equal("SmtpAuthenticationFailed", exception.Message);
        var delivery = await fixture.Db.TniReportEmailDeliveries
            .AsNoTracking()
            .SingleAsync();
        Assert.Equal(TniReportEmailDeliveryStatus.Failed, delivery.Status);
        Assert.Equal("SmtpAuthenticationFailed", delivery.LastErrorCode);
    }

    [Fact]
    public async Task MissingOrUnverifiedRecipient_IsNotSentAndDeliveryIsMarkedFailed()
    {
        await using var fixture = await Fixture.CreateAsync();
        var bytes = "%PDF-employee"u8.ToArray();
        var report = await fixture.AddReportAsync(TniReportType.Employee, bytes);
        fixture.Recipients.Employee = new ReportEmailRecipient(fixture.EmployeeUserId, "employee@example.test", false);
        fixture.Storage.Files[report.StorageKey] = bytes;

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => fixture.Service.SendReportsAsync(fixture.AssessmentId));
        Assert.Contains("RecipientUnavailable", exception.Message);

        Assert.Empty(fixture.Sender.Messages);
        var delivery = await fixture.Db.TniReportEmailDeliveries
            .AsNoTracking()
            .SingleAsync();
        Assert.Equal(TniReportEmailDeliveryStatus.Failed, delivery.Status);
    }


    [Fact]
    public async Task EmployeeReport_FailedOutcomeIncludesTwoDayInstructionAndFindings()
    {
        await using var fixture = await Fixture.CreateAsync();
        var bytes = "%PDF-synthetic-failed"u8.ToArray();
        var report = await fixture.AddReportAsync(TniReportType.Employee, bytes);
        fixture.Recipients.Employee = new ReportEmailRecipient(fixture.EmployeeUserId, "employee@example.test", true);
        fixture.Storage.Files[report.StorageKey] = bytes;
        fixture.ReportData.EmployeeData = new EmployeeApplicationReportData
        {
            Application = new ApplicationReportData
            {
                EmployeeName = "Synthetic Employee", EmployeeId = "SYN-001",
                ApplicationNumber = "SYN-APP-001", CertificationName = "Synthetic Certification", ExamCode = "AZ-204",
                AssessedAt = DateTime.UtcNow
            },
            IsWithinPolicy = false, DocumentsAnalyzed = 1, DocumentsMissing = 1,
            Findings = [new EmployeeReportFindingData("Missing evidence", "Please upload the required invoice.", TNI.Application.Features.Assessment.Models.AssessmentFindingSeverity.Warning)]
        };
        await fixture.Service.SendReportsAsync(fixture.AssessmentId);
        var message = Assert.Single(fixture.Sender.Messages);
        Assert.Equal("Failed - Synthetic Certification (AZ-204)", message.Subject);
        Assert.Contains("within 2 days", message.HtmlBody);
        Assert.Contains("Please upload the required invoice.", message.HtmlBody);
        Assert.Contains("within 2 days", message.PlainTextBody);
    }

    [Fact]
    public void YashLogo_IsEmbeddedAsInfrastructureResource()
    {
        using var stream = typeof(ReportEmailDeliveryService).Assembly
            .GetManifestResourceStream("TNI.Infrastructure.Assets.yash-logo.webp");
        Assert.NotNull(stream);
        Assert.True(stream!.Length > 1000);
    }


    [Fact]
    public async Task EmployeeSmtpFailure_DoesNotPreventHrDelivery()
    {
        await using var fixture = await Fixture.CreateAsync();
        var employeeBytes = "%PDF-employee"u8.ToArray();
        var hrBytes = "%PDF-hr"u8.ToArray();
        var employeeReport = await fixture.AddReportAsync(TniReportType.Employee, employeeBytes);
        var hrReport = await fixture.AddReportAsync(TniReportType.HR, hrBytes);
        fixture.Storage.Files[employeeReport.StorageKey] = employeeBytes;
        fixture.Storage.Files[hrReport.StorageKey] = hrBytes;
        fixture.Recipients.Employee = new ReportEmailRecipient(fixture.EmployeeUserId, "employee@example.test", true);
        fixture.Recipients.Hr = [new ReportEmailRecipient(fixture.HrUserId, "hr@example.test", true)];
        fixture.Sender.FailNext = true;

        await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.Service.SendReportsAsync(fixture.AssessmentId));

        var deliveries = await fixture.Db.TniReportEmailDeliveries.AsNoTracking().OrderBy(x => x.ReportType).ToListAsync();
        Assert.Equal(2, deliveries.Count);
        Assert.Equal(TniReportEmailDeliveryStatus.Failed, deliveries.Single(x => x.ReportType == TniReportType.Employee).Status);
        Assert.Equal(TniReportEmailDeliveryStatus.Sent, deliveries.Single(x => x.ReportType == TniReportType.HR).Status);
        Assert.Single(fixture.Sender.Messages);
        Assert.Equal(TniReportType.HR, fixture.Sender.Messages[0].ReportType);
    }

    [Fact]
    public async Task ConfiguredHrEmail_SendsHrReportWithoutIdentityUser_AndPersistsNullableUserId()
    {
        await using var fixture = await Fixture.CreateAsync();
        var employeeBytes = "%PDF-employee"u8.ToArray();
        var hrBytes = "%PDF-hr"u8.ToArray();
        var employeeReport = await fixture.AddReportAsync(TniReportType.Employee, employeeBytes);
        var hrReport = await fixture.AddReportAsync(TniReportType.HR, hrBytes);
        fixture.Storage.Files[employeeReport.StorageKey] = employeeBytes;
        fixture.Storage.Files[hrReport.StorageKey] = hrBytes;
        fixture.Recipients.Employee = new ReportEmailRecipient(fixture.EmployeeUserId, "employee@example.test", true);

        await fixture.Service.SendReportsAsync(fixture.AssessmentId);

        var hrMessage = Assert.Single(fixture.Sender.Messages, x => x.ReportType == TniReportType.HR);
        Assert.Equal("hr@example.test", hrMessage.Recipient);
        var hrDelivery = await fixture.Db.TniReportEmailDeliveries.AsNoTracking()
            .SingleAsync(x => x.ReportId == hrReport.Id);
        Assert.Null(hrDelivery.RecipientUserId);
        Assert.Equal("hr@example.test", hrDelivery.RecipientEmail);
        Assert.Equal(TniReportEmailDeliveryStatus.Sent, hrDelivery.Status);
    }

    [Fact]
    public async Task ConfiguredHrEmail_LinksExistingIdentityUserWhenEmailMatches()
    {
        await using var fixture = await Fixture.CreateAsync();
        var hrBytes = "%PDF-hr"u8.ToArray();
        var hrReport = await fixture.AddReportAsync(TniReportType.HR, hrBytes);
        fixture.Storage.Files[hrReport.StorageKey] = hrBytes;
        var identityUserId = Guid.NewGuid();
        fixture.Db.Users.Add(new ApplicationUser
        {
            Id = identityUserId,
            UserName = "hr@example.test",
            NormalizedUserName = "HR@EXAMPLE.TEST",
            Email = "hr@example.test",
            NormalizedEmail = "HR@EXAMPLE.TEST",
            EmailConfirmed = true,
            IsCompanyEmailVerified = true
        });
        await fixture.Db.SaveChangesAsync();

        await fixture.Service.SendReportsAsync(fixture.AssessmentId);

        var delivery = await fixture.Db.TniReportEmailDeliveries.AsNoTracking().SingleAsync();
        Assert.Equal(identityUserId, delivery.RecipientUserId);
        Assert.Equal("hr@example.test", delivery.RecipientEmail);
    }

    [Fact]
    public async Task ConfiguredHrEmail_CanBeOverriddenWithoutCodeChange()
    {
        await using var fixture = await Fixture.CreateAsync("hr-override@example.test");
        var hrBytes = "%PDF-hr"u8.ToArray();
        var hrReport = await fixture.AddReportAsync(TniReportType.HR, hrBytes);
        fixture.Storage.Files[hrReport.StorageKey] = hrBytes;

        await fixture.Service.SendReportsAsync(fixture.AssessmentId);

        Assert.Equal("hr-override@example.test", Assert.Single(fixture.Sender.Messages).Recipient);
        var delivery = await fixture.Db.TniReportEmailDeliveries.AsNoTracking().SingleAsync();
        Assert.Equal("hr-override@example.test", delivery.RecipientEmail);
    }

    [Fact]
    public async Task MissingHrMailbox_DoesNotInventRecipientOrSendHrReport()
    {
        await using var fixture = await Fixture.CreateAsync(hrEmail: null);
        var bytes = "%PDF-hr"u8.ToArray();
        var report = await fixture.AddReportAsync(TniReportType.HR, bytes);
        fixture.Storage.Files[report.StorageKey] = bytes;

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => fixture.Service.SendReportsAsync(fixture.AssessmentId));

        Assert.Contains("HrRecipientUnavailable", exception.Message);
        Assert.Empty(fixture.Sender.Messages);
        Assert.Empty(await fixture.Db.TniReportEmailDeliveries.AsNoTracking().ToListAsync());
    }

    [Fact]
    public async Task HrMailboxMatchingEmployeeRecipient_IsRejectedAndNeverReceivesHrReport()
    {
        await using var fixture = await Fixture.CreateAsync("employee@example.test");
        var employeeBytes = "%PDF-employee"u8.ToArray();
        var hrBytes = "%PDF-hr"u8.ToArray();
        var employeeReport = await fixture.AddReportAsync(TniReportType.Employee, employeeBytes);
        var hrReport = await fixture.AddReportAsync(TniReportType.HR, hrBytes);
        fixture.Storage.Files[employeeReport.StorageKey] = employeeBytes;
        fixture.Storage.Files[hrReport.StorageKey] = hrBytes;
        fixture.Recipients.Employee = new ReportEmailRecipient(
            fixture.EmployeeUserId,
            "employee@example.test",
            true);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => fixture.Service.SendReportsAsync(fixture.AssessmentId));

        Assert.Contains("HrRecipientUnavailable", exception.Message);
        Assert.Single(fixture.Sender.Messages);
        Assert.Equal(TniReportType.Employee, fixture.Sender.Messages[0].ReportType);
        Assert.False(await fixture.Db.TniReportEmailDeliveries
            .AsNoTracking()
            .AnyAsync(x => x.ReportId == hrReport.Id));
    }

    private sealed class Fixture : IAsyncDisposable
    {
        private readonly SqliteConnection _connection;
        public TNIIntelligenceDbContext Db { get; }
        public Guid AssessmentId { get; } = Guid.NewGuid();
        public Guid ApplicationId { get; } = Guid.NewGuid();
        public Guid EmployeeUserId { get; } = Guid.NewGuid();
        public Guid HrUserId { get; } = Guid.NewGuid();
        public FakeRecipients Recipients { get; } = new();
        public FakeReportDataProvider ReportData { get; } = new();
        public FakeStorage Storage { get; } = new();
        public FakeSender Sender { get; } = new();
        public ReportEmailDeliveryService Service { get; }

        private Fixture(SqliteConnection connection, TNIIntelligenceDbContext db, string? hrEmail)
        {
            _connection = connection;
            Db = db;
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ReportEmail:MaxAttachmentBytes"] = "15728640",
                    ["ReportEmail:HrEmail"] = hrEmail
                }).Build();

            Service = new ReportEmailDeliveryService(
                Db,
                new TniReportEmailDeliveryRepository(Db),
                Recipients,
                Sender,
                Storage,
                configuration,
                NullLogger<ReportEmailDeliveryService>.Instance,
                ReportData);
        }

        public static async Task<Fixture> CreateAsync(string? hrEmail = "hr@example.test")
        {
            var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();
            var options = new DbContextOptionsBuilder<TNIIntelligenceDbContext>()
                .UseSqlite(connection)
                .Options;
            var db = new TNIIntelligenceDbContext(options);
            await db.Database.EnsureCreatedAsync();
            await db.Database.ExecuteSqlRawAsync("PRAGMA foreign_keys = OFF;");
            return new Fixture(connection, db, hrEmail);
        }

        public async Task<TniApplicationReport> AddReportAsync(TniReportType type, byte[] bytes)
        {
            var key = $"reports/{AssessmentId:N}/{(type == TniReportType.Employee ? "employee" : "hr")}.pdf";
            var report = TniApplicationReport.Create(
                ApplicationId,
                AssessmentId,
                type,
                key,
                bytes.LongLength,
                Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant());
            Db.TniApplicationReports.Add(report);
            await Db.SaveChangesAsync();
            return report;
        }

        public async ValueTask DisposeAsync()
        {
            await Db.DisposeAsync();
            await _connection.DisposeAsync();
        }
    }

    private sealed class FakeReportDataProvider : IApplicationReportDataProvider
    {
        public EmployeeApplicationReportData EmployeeData { get; set; } = new()
        {
            Application = new ApplicationReportData
            {
                EmployeeName = "Synthetic Employee", EmployeeId = "SYN-001",
                ApplicationNumber = "SYN-APP-001", CertificationName = "Synthetic Certification", ExamCode = "AZ-204",
                AssessedAt = DateTime.UtcNow, ApprovedAmount = 1000m, ActualAmountPaid = 900m
            },
            IsWithinPolicy = true, DocumentsAnalyzed = 2, DocumentsMissing = 0
        };

        public Task<EmployeeApplicationReportData> GetEmployeeReportDataAsync(Guid id, CancellationToken ct = default) =>
            Task.FromResult(EmployeeData);
        public Task<HrApplicationReportData> GetHrReportDataAsync(Guid id, CancellationToken ct = default) =>
            Task.FromResult(new HrApplicationReportData());
    }

    private sealed class FakeRecipients : IReportEmailRecipientProvider
    {
        public ReportEmailRecipient Employee { get; set; } = new(Guid.NewGuid(), null, false);
        public IReadOnlyList<ReportEmailRecipient> Hr { get; set; } = [];

        public Task<ReportEmailRecipient> GetEmployeeRecipientAsync(Guid applicationId, CancellationToken ct = default) =>
            Task.FromResult(Employee);

        public Task<IReadOnlyList<ReportEmailRecipient>> GetAuthorizedHrRecipientsAsync(CancellationToken ct = default) =>
            Task.FromResult(Hr);
    }

    private sealed class FakeStorage : IDocumentStorageService
    {
        public Dictionary<string, byte[]> Files { get; } = [];
        public Task<StoredDocumentResult> SaveAsync(Stream content, long maxAllowedBytes, CancellationToken ct = default) =>
            throw new NotSupportedException();
        public Task<StoredDocumentResult> SaveAtAsync(Stream content, string key, long maxAllowedBytes, string contentType, CancellationToken ct = default) =>
            throw new NotSupportedException();
        public Task<Stream> OpenReadAsync(string key, CancellationToken ct = default) =>
            Task.FromResult<Stream>(new MemoryStream(Files[key], writable: false));
        public Task DeleteAsync(string key, CancellationToken ct = default) => Task.CompletedTask;
    }

    private sealed class FakeSender : IReportEmailSender
    {
        public List<ReportEmailMessage> Messages { get; } = [];
        public bool FailNext { get; set; }
        public Exception? FailWith { get; set; }

        public Task SendReportAsync(ReportEmailMessage message, CancellationToken ct = default)
        {
            if (FailWith is { } failure)
            {
                FailWith = null;
                throw failure;
            }
            if (FailNext)
            {
                FailNext = false;
                throw new IOException("Synthetic SMTP failure.");
            }
            Messages.Add(message);
            return Task.CompletedTask;
        }
    }
}
