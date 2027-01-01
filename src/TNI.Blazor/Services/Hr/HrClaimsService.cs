using System.Globalization;
using TNI.Blazor.Models.Hr;
using TNI.Blazor.Services.Authentication;

namespace TNI.Blazor.Services.Hr;

public sealed class HrClaimsService(AuthenticatedApiClient apiClient)
{
    public Task<HrClaimQueueResponse?> GetQueueAsync(
        string? search,
        string? status,
        string sort,
        string direction,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var query = new List<string>
        {
            $"sort={Uri.EscapeDataString(sort)}",
            $"direction={Uri.EscapeDataString(direction)}",
            $"page={page.ToString(CultureInfo.InvariantCulture)}",
            $"pageSize={pageSize.ToString(CultureInfo.InvariantCulture)}"
        };
        if (!string.IsNullOrWhiteSpace(search)) query.Add($"search={Uri.EscapeDataString(search.Trim())}");
        if (!string.IsNullOrWhiteSpace(status)) query.Add($"status={Uri.EscapeDataString(status)}");
        return apiClient.GetAsync<HrClaimQueueResponse>($"api/hr/claims?{string.Join("&", query)}", cancellationToken);
    }

    public Task<byte[]?> DownloadReportAsync(Guid applicationId, Guid reportId, CancellationToken cancellationToken = default) =>
        apiClient.DownloadAsync($"api/hr/claims/{applicationId:D}/reports/{reportId:D}/download", cancellationToken);

    public Task<byte[]?> DownloadDocumentAsync(Guid applicationId, Guid documentId, CancellationToken cancellationToken = default) =>
        apiClient.DownloadAsync($"api/hr/claims/{applicationId:D}/documents/{documentId:D}/download", cancellationToken);

    public Task<Stream?> DownloadDocumentStreamAsync(Guid applicationId, Guid documentId, CancellationToken cancellationToken = default) =>
        apiClient.DownloadStreamAsync($"api/hr/claims/{applicationId:D}/documents/{documentId:D}/download", cancellationToken);

    public Task<HrClaimDetailsResponse?> GetDetailsAsync(
        Guid applicationId,
        CancellationToken cancellationToken = default) =>
        apiClient.GetAsync<HrClaimDetailsResponse>($"api/hr/claims/{applicationId:D}", cancellationToken);
    public Task<HrDecisionResponse?> SubmitDecisionAsync(
        Guid applicationId,
        string action,
        HrDecisionRequest request,
        string idempotencyKey,
        CancellationToken cancellationToken = default) =>
        apiClient.PostWithHeaderAsync<HrDecisionRequest, HrDecisionResponse>(
            $"api/hr/claims/{applicationId:D}/{action}", request, "Idempotency-Key", idempotencyKey, cancellationToken);

    public Task<HrAssessmentRecoveryResponse?> ReprocessAssessmentAsync(
        Guid applicationId,
        CancellationToken cancellationToken = default) =>
        apiClient.PostAsync<object, HrAssessmentRecoveryResponse>(
            $"api/hr/claims/{applicationId:D}/reprocess-assessment", new { }, cancellationToken);

    public Task<HrDocumentActionResponse?> VerifyDocumentAsync(Guid applicationId, Guid documentId,
        CancellationToken cancellationToken = default) =>
        apiClient.PostAsync<object, HrDocumentActionResponse>(
            $"api/hr/claims/{applicationId:D}/documents/{documentId:D}/verify", new { }, cancellationToken);

    public Task<HrDocumentActionResponse?> AnalyzeDocumentAsync(Guid applicationId, Guid documentId,
        CancellationToken cancellationToken = default) =>
        apiClient.PostAsync<object, HrDocumentActionResponse>(
            $"api/hr/claims/{applicationId:D}/documents/{documentId:D}/analyze", new { }, cancellationToken);

    public Task<HrDocumentActionResponse?> ResendEmailAsync(Guid applicationId,
        CancellationToken cancellationToken = default) =>
        apiClient.PostAsync<object, HrDocumentActionResponse>(
            $"api/hr/claims/{applicationId:D}/resend-email", new { }, cancellationToken);

    public Task<HrDocumentActionResponse?> ResolveManualDocumentReviewAsync(Guid applicationId, Guid documentId,
        bool verified, string notes, CancellationToken cancellationToken = default) =>
        apiClient.PostAsync<object, HrDocumentActionResponse>(
            $"api/hr/claims/{applicationId:D}/documents/{documentId:D}/manual-review",
            new { verified, notes }, cancellationToken);

    public Task<HrDocumentActionResponse?> UnlockReplacementAsync(Guid applicationId, Guid documentId,
        string reason, CancellationToken cancellationToken = default) =>
        apiClient.PostAsync<object, HrDocumentActionResponse>(
            $"api/hr/claims/{applicationId:D}/documents/{documentId:D}/unlock-replacement", new { reason }, cancellationToken);
    public Task<HrDocumentActionResponse?> OverrideFindingAsync(Guid applicationId,
        string findingKey, string label, string reason, CancellationToken cancellationToken = default) =>
        apiClient.PostAsync<object, HrDocumentActionResponse>(
            $"api/hr/claims/{applicationId:D}/assessment/findings/override", new { findingKey, label, reason }, cancellationToken);
}
