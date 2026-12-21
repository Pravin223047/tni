using System.Security.Cryptography;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using TNI.Application.Abstractions.Email;
using TNI.Application.Abstractions.Persistence;
using TNI.Application.Abstractions.Storage;
using TNI.Domain.Entities;
using TNI.Domain.Enums;
using TNI.Infrastructure.Persistence.Context;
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
    }

    [Fact]
    public async Task HrReport_SendsOnlyToConfiguredAuthorizedHrRecipients()
    {
        await using var fixture = await Fixture.CreateAsync();
        var bytes = "%PDF-synthetic-hr"u8.ToArray();
        var report = await fixture.AddReportAsync(TniReportType.HR, bytes);
        fixture.Recipients.Hr =
        [
            new ReportEmailRecipient(fixture.HrUserId, "hr@example.test", true)
        ];
        fixture.Storage.Files[report.StorageKey] = bytes;

        await fixture.Service.SendReportsAsync(fixture.AssessmentId);

        var sent = Assert.Single(fixture.Sender.Messages);
        Assert.Equal("hr@example.test", sent.Recipient);
        Assert.Equal("tni-report-hr.pdf", sent.AttachmentFileName);
        Assert.Equal(TniReportType.HR, sent.ReportType);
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

        await Assert.ThrowsAsync<IOException>(() => fixture.Service.SendReportsAsync(fixture.AssessmentId));
        await fixture.Service.SendReportsAsync(fixture.AssessmentId);

        Assert.Single(fixture.Sender.Messages);
        var delivery = await fixture.Db.TniReportEmailDeliveries.SingleAsync();
        Assert.Equal(TniReportEmailDeliveryStatus.Sent, delivery.Status);
        Assert.Equal(2, delivery.AttemptCount);
    }

    [Fact]
    public async Task MissingOrUnverifiedRecipient_IsNotSentAndDeliveryIsMarkedFailed()
    {
        await using var fixture = await Fixture.CreateAsync();
        var bytes = "%PDF-employee"u8.ToArray();
        var report = await fixture.AddReportAsync(TniReportType.Employee, bytes);
        fixture.Recipients.Employee = new ReportEmailRecipient(fixture.EmployeeUserId, null, false);
        fixture.Storage.Files[report.StorageKey] = bytes;

        await fixture.Service.SendReportsAsync(fixture.AssessmentId);

        Assert.Empty(fixture.Sender.Messages);
        var delivery = await fixture.Db.TniReportEmailDeliveries.SingleAsync();
        Assert.Equal(TniReportEmailDeliveryStatus.Failed, delivery.Status);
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
        public FakeStorage Storage { get; } = new();
        public FakeSender Sender { get; } = new();
        public ReportEmailDeliveryService Service { get; }

        private Fixture(SqliteConnection connection, TNIIntelligenceDbContext db)
        {
            _connection = connection;
            Db = db;
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ReportEmail:MaxAttachmentBytes"] = "15728640"
                }).Build();

            Service = new ReportEmailDeliveryService(
                Db,
                new TniReportEmailDeliveryRepository(Db),
                Recipients,
                Sender,
                Storage,
                configuration,
                NullLogger<ReportEmailDeliveryService>.Instance);
        }

        public static async Task<Fixture> CreateAsync()
        {
            var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();
            var options = new DbContextOptionsBuilder<TNIIntelligenceDbContext>()
                .UseSqlite(connection)
                .Options;
            var db = new TNIIntelligenceDbContext(options);
            await db.Database.EnsureCreatedAsync();
            await db.Database.ExecuteSqlRawAsync("PRAGMA foreign_keys = OFF;");
            return new Fixture(connection, db);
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

        public Task SendReportAsync(ReportEmailMessage message, CancellationToken ct = default)
        {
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
