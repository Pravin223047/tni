using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using TNI.Infrastructure.Storage;
namespace TNI.Infrastructure.Tests.Storage;
public sealed class LocalDocumentStorageDeterministicKeyTests
{
 [Fact] public async Task SaveAtAsync_UsesExactKeyAndComputesSha256()
 {
  var root = Path.Combine(Path.GetTempPath(), "tni-report-tests", Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
  try { var service = new LocalDocumentStorageService(new Env(root)); var bytes = "synthetic-pdf"u8.ToArray(); var result = await service.SaveAtAsync(new MemoryStream(bytes), "reports/assessment/employee.pdf", 1024, "application/pdf"); Assert.Equal("reports/assessment/employee.pdf", result.StorageKey); Assert.Equal(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)).ToLowerInvariant(), result.Sha256Hash); Assert.True(service.Contains(result.StorageKey)); var again = await service.SaveAtAsync(new MemoryStream("replacement"u8.ToArray()), result.StorageKey, 1024, "application/pdf"); Assert.Equal(result.StorageKey, again.StorageKey); }
  finally { Directory.Delete(root, true); }
 }
 [Fact] public async Task SaveAtAsync_RejectsTraversalKey()
 {
  var root = Path.Combine(Path.GetTempPath(), "tni-report-tests", Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
  try { var service = new LocalDocumentStorageService(new Env(root)); await Assert.ThrowsAsync<ArgumentException>(() => service.SaveAtAsync(new MemoryStream([1]), "reports/../escape.pdf", 10, "application/pdf")); } finally { Directory.Delete(root, true); }
 }
 [Fact] public async Task SaveAtAsync_RejectsOversizedContent()
 {
  var root = Path.Combine(Path.GetTempPath(), "tni-report-tests", Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
  try { var service = new LocalDocumentStorageService(new Env(root)); await Assert.ThrowsAsync<InvalidOperationException>(() => service.SaveAtAsync(new MemoryStream([1,2,3]), "reports/a.pdf", 2, "application/pdf")); } finally { Directory.Delete(root, true); }
 }
 private sealed class Env(string root) : IHostEnvironment { public string EnvironmentName { get; set; } = Environments.Development; public string ApplicationName { get; set; } = "Tests"; public string ContentRootPath { get; set; } = root; public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider(); }
}
