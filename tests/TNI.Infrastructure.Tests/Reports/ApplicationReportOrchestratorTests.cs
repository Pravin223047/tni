using System.Collections.Concurrent;
using System.Security.Cryptography;
using Microsoft.Extensions.Logging.Abstractions;
using TNI.Application.Abstractions.Persistence;
using TNI.Application.Abstractions.Reports;
using TNI.Application.Abstractions.Storage;
using TNI.Application.Features.Reports.Models;
using TNI.Domain.Entities;
using TNI.Domain.Enums;
using TNI.Infrastructure.Reports;

namespace TNI.Infrastructure.Tests.Reports;

public sealed class ApplicationReportOrchestratorTests
{
    [Fact]
    public async Task GenerateAllAsync_PersistsBothAudienceReportsWithHashesAndMetadata()
    {
        var fixture = new OrchestrationFixture();
        await fixture.Orchestrator.GenerateAllAsync(fixture.AssessmentId);

        Assert.Equal(2, fixture.State.Reports.Count);
        Assert.Contains(fixture.State.Reports, x => x.ReportType == TniReportType.Employee);
        Assert.Contains(fixture.State.Reports, x => x.ReportType == TniReportType.HR);

        foreach (var report in fixture.State.Reports)
        {
            var bytes = fixture.Storage.Files[report.StorageKey];
            Assert.Equal(bytes.LongLength, report.FileSizeBytes);
            Assert.Equal(
                Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(),
                report.Sha256Hash);
        }

        Assert.Contains($"reports/{fixture.AssessmentId:N}/employee.pdf", fixture.Storage.Files.Keys);
        Assert.Contains($"reports/{fixture.AssessmentId:N}/hr.pdf", fixture.Storage.Files.Keys);
    }

    [Fact]
    public async Task GenerateAllAsync_WhenCalledTwice_DoesNotDuplicateReportsOrRegenerate()
    {
        var fixture = new OrchestrationFixture();

        await fixture.Orchestrator.GenerateAllAsync(fixture.AssessmentId);
        var employeeCalls = fixture.Generator.EmployeeCalls;
        var hrCalls = fixture.Generator.HrCalls;

        await fixture.Orchestrator.GenerateAllAsync(fixture.AssessmentId);

        Assert.Equal(2, fixture.State.Reports.Count);
        Assert.Equal(employeeCalls, fixture.Generator.EmployeeCalls);
        Assert.Equal(hrCalls, fixture.Generator.HrCalls);
    }

    [Fact]
    public async Task GenerateAllAsync_ConcurrentCalls_OnlyOneCallClaimsEachReport()
    {
        var fixture = new OrchestrationFixture();
        await Task.WhenAll(
            fixture.Orchestrator.GenerateAllAsync(fixture.AssessmentId),
            fixture.Orchestrator.GenerateAllAsync(fixture.AssessmentId));

        Assert.Equal(2, fixture.State.Reports.Count);
        Assert.Equal(1, fixture.Generator.EmployeeCalls);
        Assert.Equal(1, fixture.Generator.HrCalls);
    }

    [Fact]
    public async Task GenerateAllAsync_WhenBlobFails_MarksLifecycleFailedAndRetrySucceeds()
    {
        var fixture = new OrchestrationFixture();
        fixture.Storage.FailNextSave = true;

        await Assert.ThrowsAsync<IOException>(
            () => fixture.Orchestrator.GenerateAllAsync(fixture.AssessmentId));

        var employeeState = fixture.State.Generations[(fixture.AssessmentId, TniReportType.Employee)];
        Assert.Equal(TniReportGenerationStatus.Failed, employeeState.Status);

        await fixture.Orchestrator.GenerateAllAsync(fixture.AssessmentId);

        Assert.Equal(2, fixture.State.Reports.Count);
        Assert.Equal(TniReportGenerationStatus.Completed, employeeState.Status);
    }

    [Fact]
    public async Task GenerateAllAsync_WhenDatabaseCommitFails_RetryReusesDeterministicBlobKey()
    {
        var fixture = new OrchestrationFixture();
        fixture.UnitOfWork.FailNextCommit = true;

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => fixture.Orchestrator.GenerateAllAsync(fixture.AssessmentId));

        var employeeKey = $"reports/{fixture.AssessmentId:N}/employee.pdf";
        Assert.True(fixture.Storage.Files.ContainsKey(employeeKey));
        Assert.Empty(fixture.State.Reports);

        await fixture.Orchestrator.GenerateAllAsync(fixture.AssessmentId);

        Assert.Equal(2, fixture.State.Reports.Count);
        Assert.Equal(2, fixture.Storage.SaveCallsByKey[employeeKey]);
        Assert.Equal(TniReportGenerationStatus.Completed,
            fixture.State.Generations[(fixture.AssessmentId, TniReportType.Employee)].Status);
    }

    [Fact]
    public async Task GenerateAllAsync_WhenLifecycleCompletionFails_ReconcilesFromPersistedMetadata()
    {
        var fixture = new OrchestrationFixture();
        fixture.Generations.FailNextMarkCompleted = true;

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => fixture.Orchestrator.GenerateAllAsync(fixture.AssessmentId));

        Assert.Single(fixture.State.Reports);
        var employeeCalls = fixture.Generator.EmployeeCalls;

        await fixture.Orchestrator.GenerateAllAsync(fixture.AssessmentId);

        Assert.Equal(2, fixture.State.Reports.Count);
        Assert.Equal(employeeCalls, fixture.Generator.EmployeeCalls);
        Assert.Equal(TniReportGenerationStatus.Completed,
            fixture.State.Generations[(fixture.AssessmentId, TniReportType.Employee)].Status);
    }

    [Fact]
    public async Task GenerateAllAsync_UsesAudienceSpecificGeneratorAndStorageKeys()
    {
        var fixture = new OrchestrationFixture();
        await fixture.Orchestrator.GenerateAllAsync(fixture.AssessmentId);

        var employeeKey = $"reports/{fixture.AssessmentId:N}/employee.pdf";
        var hrKey = $"reports/{fixture.AssessmentId:N}/hr.pdf";

        Assert.Equal("employee-safe", System.Text.Encoding.UTF8.GetString(fixture.Storage.Files[employeeKey])[5..]);
        Assert.Equal("hr-internal-only", System.Text.Encoding.UTF8.GetString(fixture.Storage.Files[hrKey])[5..]);
        Assert.DoesNotContain("hr-internal-only", System.Text.Encoding.UTF8.GetString(fixture.Storage.Files[employeeKey]));
    }

    private sealed class OrchestrationFixture
    {
        public Guid AssessmentId { get; } = Guid.NewGuid();
        public Guid ApplicationId { get; } = Guid.NewGuid();
        public FakeState State { get; } = new();
        public FakeStorage Storage { get; } = new();
        public FakeGenerator Generator { get; }
        public FakeLifecycleRepository Generations { get; }
        public FakeUnitOfWork UnitOfWork { get; }
        public ApplicationReportOrchestrator Orchestrator { get; }

        public OrchestrationFixture()
        {
            Generator = new FakeGenerator();
            Generations = new FakeLifecycleRepository(State);
            UnitOfWork = new FakeUnitOfWork(State);
            var provider = new FakeDataProvider(ApplicationId, AssessmentId);
            Orchestrator = new ApplicationReportOrchestrator(
                provider,
                Generator,
                Storage,
                new FakeReportRepository(State),
                Generations,
                UnitOfWork,
                NullLogger<ApplicationReportOrchestrator>.Instance);
        }
    }

    private sealed class FakeState
    {
        public ConcurrentDictionary<(Guid AssessmentId, TniReportType Type), TniReportGeneration> Generations { get; } = new();
        public List<TniApplicationReport> Reports { get; } = [];
        public List<TniApplicationReport> PendingReports { get; } = [];
        public object Sync { get; } = new();
    }

    private sealed class FakeDataProvider(Guid applicationId, Guid assessmentId) : IApplicationReportDataProvider
    {
        public Task<EmployeeApplicationReportData> GetEmployeeReportDataAsync(Guid id, CancellationToken ct = default)
        {
            Assert.Equal(assessmentId, id);
            return Task.FromResult(new EmployeeApplicationReportData
            {
                Application = new ApplicationReportData { ApplicationId = applicationId, AssessmentId = assessmentId }
            });
        }

        public Task<HrApplicationReportData> GetHrReportDataAsync(Guid id, CancellationToken ct = default)
        {
            Assert.Equal(assessmentId, id);
            return Task.FromResult(new HrApplicationReportData
            {
                Application = new ApplicationReportData { ApplicationId = applicationId, AssessmentId = assessmentId }
            });
        }
    }

    private sealed class FakeGenerator : IApplicationReportGenerator
    {
        private int _employeeCalls;
        private int _hrCalls;
        public int EmployeeCalls => _employeeCalls;
        public int HrCalls => _hrCalls;

        public async Task<byte[]> GenerateEmployeeReportAsync(Guid id, CancellationToken ct = default)
        {
            Interlocked.Increment(ref _employeeCalls);
            await Task.Yield();
            ct.ThrowIfCancellationRequested();
            return "%PDF-employee-safe"u8.ToArray();
        }

        public async Task<byte[]> GenerateHrReportAsync(Guid id, CancellationToken ct = default)
        {
            Interlocked.Increment(ref _hrCalls);
            await Task.Yield();
            ct.ThrowIfCancellationRequested();
            return "%PDF-hr-internal-only"u8.ToArray();
        }
    }

    private sealed class FakeStorage : IDocumentStorageService
    {
        public ConcurrentDictionary<string, byte[]> Files { get; } = new();
        public ConcurrentDictionary<string, int> SaveCallsByKey { get; } = new();
        public bool FailNextSave { get; set; }

        public Task<StoredDocumentResult> SaveAsync(Stream content, long maxAllowedBytes, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public async Task<StoredDocumentResult> SaveAtAsync(Stream content, string key, long maxAllowedBytes, string contentType, CancellationToken ct = default)
        {
            if (FailNextSave) { FailNextSave = false; throw new IOException("Synthetic Blob failure."); }
            using var memory = new MemoryStream();
            await content.CopyToAsync(memory, ct);
            var bytes = memory.ToArray();
            Files[key] = bytes;
            SaveCallsByKey.AddOrUpdate(key, 1, (_, count) => count + 1);
            return new StoredDocumentResult(key, bytes.LongLength,
                Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant());
        }

        public Task<Stream> OpenReadAsync(string key, CancellationToken ct = default) =>
            Task.FromResult<Stream>(new MemoryStream(Files[key], writable: false));

        public Task DeleteAsync(string key, CancellationToken ct = default)
        {
            Files.TryRemove(key, out _);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeReportRepository(FakeState state) : ITniApplicationReportRepository
    {
        public Task AddAsync(TniApplicationReport report, CancellationToken ct = default)
        {
            lock (state.Sync) state.PendingReports.Add(report);
            return Task.CompletedTask;
        }

        public Task<TniApplicationReport?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
            Task.FromResult(state.Reports.SingleOrDefault(x => x.Id == id));

        public Task<IReadOnlyList<TniApplicationReport>> GetByApplicationIdAsync(Guid id, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<TniApplicationReport>>(state.Reports.Where(x => x.ApplicationId == id).ToArray());

        public Task<IReadOnlyList<TniApplicationReport>> GetByAssessmentIdAsync(Guid id, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<TniApplicationReport>>(state.Reports.Where(x => x.AssessmentId == id).ToArray());
    }

    private sealed class FakeLifecycleRepository(FakeState state) : ITniReportGenerationRepository
    {
        public bool FailNextMarkCompleted { get; set; }

        public Task<TniReportGeneration> GetOrCreateAsync(Guid appId, Guid assessmentId, TniReportType type, CancellationToken ct = default)
        {
            var row = state.Generations.GetOrAdd(
                (assessmentId, type),
                _ => TniReportGeneration.Create(appId, assessmentId, type));
            return Task.FromResult(row);
        }

        public Task<bool> TryClaimAsync(Guid id, CancellationToken ct = default)
        {
            var row = state.Generations.Values.Single(x => x.Id == id);
            lock (row)
            {
                if (row.Status is TniReportGenerationStatus.Processing or TniReportGenerationStatus.Completed)
                    return Task.FromResult(false);
                row.MarkProcessing();
                return Task.FromResult(true);
            }
        }

        public Task MarkCompletedAsync(Guid id, CancellationToken ct = default)
        {
            if (FailNextMarkCompleted) { FailNextMarkCompleted = false; throw new InvalidOperationException("Synthetic lifecycle failure."); }
            var row = state.Generations.Values.Single(x => x.Id == id);
            lock (row) row.MarkCompleted();
            return Task.CompletedTask;
        }

        public Task MarkFailedAsync(Guid id, string code, CancellationToken ct = default)
        {
            var row = state.Generations.Values.Single(x => x.Id == id);
            lock (row) row.MarkFailed(code);
            return Task.CompletedTask;
        }

        public Task<TniReportGeneration?> GetAsync(Guid assessmentId, TniReportType type, CancellationToken ct = default) =>
            Task.FromResult<TniReportGeneration?>(null);
    }

    private sealed class FakeUnitOfWork(FakeState state) : IUnitOfWork
    {
        public bool FailNextCommit { get; set; }

        public Task<int> SaveChangesAsync(CancellationToken ct = default)
        {
            lock (state.Sync)
            {
                if (FailNextCommit)
                {
                    FailNextCommit = false;
                    state.PendingReports.Clear();
                    throw new InvalidOperationException("Synthetic database commit failure.");
                }
                state.Reports.AddRange(state.PendingReports);
                var count = state.PendingReports.Count;
                state.PendingReports.Clear();
                return Task.FromResult(count);
            }
        }

        public async Task ExecuteInTransactionAsync(Func<CancellationToken, Task> operation, CancellationToken ct = default)
        {
            await operation(ct);
            await SaveChangesAsync(ct);
        }
    }
}
