using TNI.Blazor.Models.Applications;
using TNI.Blazor.Services.Authentication;

using System.Net.Http.Headers;

namespace TNI.Blazor.Services.Applications;

public sealed class MyApplicationsService
{
    private readonly AuthenticatedApiClient _apiClient;
    private IReadOnlyList<MyApplicationSummary>? _cachedApplications;
    private DateTimeOffset _cachedAt;
    private Task<IReadOnlyList<MyApplicationSummary>>? _inFlight;
    private readonly object _inFlightGate = new();

    public MyApplicationsService(AuthenticatedApiClient apiClient)
    {
        _apiClient = apiClient;
    }

    public async Task<IReadOnlyList<MyApplicationSummary>> GetMyApplicationsAsync(
        CancellationToken cancellationToken = default)
    {
        if (_cachedApplications is not null && DateTimeOffset.UtcNow - _cachedAt < TimeSpan.FromSeconds(30))
            return _cachedApplications;
        // Dashboard and header search request the same list at the
        // same time; share one in-flight request instead of doubling
        // the API load and racing the cache. A caller's timeout (the
        // header search gives up after 3s) must not cancel the shared
        // request the dashboard is still waiting on.
        Task<IReadOnlyList<MyApplicationSummary>> inFlight;
        lock (_inFlightGate)
        {
            _inFlight ??= FetchMyApplicationsAsync();
            inFlight = _inFlight;
        }
        try
        {
            return await inFlight.WaitAsync(cancellationToken);
        }
        finally
        {
            if (inFlight.IsCompleted)
            {
                lock (_inFlightGate)
                {
                    if (ReferenceEquals(_inFlight, inFlight)) _inFlight = null;
                }
            }
        }
    }

    private async Task<IReadOnlyList<MyApplicationSummary>> FetchMyApplicationsAsync()
    {
        try
        {
            // Bound the shared fetch itself: with CancellationToken.None a
            // hung request stayed in-flight forever and every retry joined
            // the same hung task, so the page timed out empty every time.
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(25));
            var applications = await _apiClient.GetAsync<List<MyApplicationSummary>>(
                "api/applications/my-applications",
                timeout.Token);
            _cachedApplications = applications
                ?? throw new InvalidDataException(
                    "The applications API returned an empty response.");
            _cachedAt = DateTimeOffset.UtcNow;
            return _cachedApplications;
        }
        catch (Exception) when (_cachedApplications is not null)
        {
            // Serve the last known list instead of an empty page when a
            // refresh fails or times out.
            return _cachedApplications;
        }
        finally
        {
            lock (_inFlightGate) { _inFlight = null; }
        }
    }

    public async Task<ApplicationDetails> GetApplicationDetailsAsync(
        Guid applicationId,
        CancellationToken cancellationToken = default)
    {
        var application = await _apiClient.GetAsync<ApplicationDetails>(
            $"api/applications/{applicationId}",
            cancellationToken);

        return application
            ?? throw new InvalidDataException(
                "The application details API returned an empty response.");
    }

    public async Task<Guid> CreateApplicationAsync(
        CreateApplicationRequest request,
        CancellationToken cancellationToken = default)
    {
        var response = await _apiClient.PostAsync<CreateApplicationRequest, CreateApplicationResponse>(
            "api/applications",
            request,
            cancellationToken);

        return response?.ApplicationId
            ?? throw new InvalidDataException(
                "The application API returned an empty response.");
    }

    public async Task<Guid?> GetBySubmissionKeyAsync(Guid key, CancellationToken cancellationToken = default)
    {
        try
        {
            var result = await _apiClient.GetAsync<SubmissionRecoveryResponse>(
                $"api/applications/by-submission-key/{key:D}", cancellationToken);
            return result?.ApplicationId;
        }
        catch (ApiRequestException exception) when (exception.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    private sealed record SubmissionRecoveryResponse(Guid ApplicationId);

    public async Task<IReadOnlyList<ApplicationDocumentItem>> GetDocumentsAsync(
        Guid applicationId,
        CancellationToken cancellationToken = default)
    {
        return await _apiClient.GetAsync<List<ApplicationDocumentItem>>(
            $"api/applications/{applicationId}/documents",
            cancellationToken)
            ?? throw new InvalidDataException(
                "The documents API returned an empty response.");
    }

    public async Task<IReadOnlyList<ApplicationDocumentHistoryItem>> GetDocumentHistoryAsync(
        Guid applicationId,
        CancellationToken cancellationToken = default)
    {
        return await _apiClient.GetAsync<List<ApplicationDocumentHistoryItem>>(
            $"api/applications/{applicationId}/documents/history",
            cancellationToken)
            ?? throw new InvalidDataException(
                "The document history API returned an empty response.");
    }

    public async Task<DocumentUploadResponse> UploadDocumentAsync(
        Guid applicationId,
        int documentType,
        string fileName,
        string contentType,
        Stream content,
        bool confirmReplacement,
        CancellationToken cancellationToken = default)
    {
        using var multipart = new MultipartFormDataContent();
        multipart.Add(new StringContent(documentType.ToString()), "DocumentType");
        multipart.Add(new StringContent(confirmReplacement.ToString()), "ConfirmReplacement");
        using var fileContent = new StreamContent(content);
        fileContent.Headers.ContentType =
            new MediaTypeHeaderValue(
                string.IsNullOrWhiteSpace(contentType)
                    ? "application/octet-stream"
                    : contentType);
        multipart.Add(fileContent, "File", fileName);

        return await _apiClient.PostMultipartAsync<DocumentUploadResponse>(
            $"api/applications/{applicationId}/documents",
            multipart,
            cancellationToken)
            ?? throw new InvalidDataException(
                "The document upload API returned an empty response.");
    }

    public async Task<EmployeeReviewStatus> GetReviewStatusAsync(Guid applicationId, CancellationToken cancellationToken = default)
    {
        return await _apiClient.GetAsync<EmployeeReviewStatus>(
            $"api/applications/{applicationId}/review-status", cancellationToken)
            ?? throw new InvalidDataException("The review status API returned an empty response.");
    }

    public async Task RefreshReviewStatusAsync(
        Guid applicationId, CancellationToken cancellationToken = default) =>
        await _apiClient.PostAsync<object, object>(
            $"api/applications/{applicationId}/review-status/refresh", new { }, cancellationToken);

    public async Task<IReadOnlyList<EmployeeTimelineEvent>> GetTimelineAsync(
        Guid applicationId, CancellationToken cancellationToken = default) =>
        await _apiClient.GetAsync<List<EmployeeTimelineEvent>>(
            $"api/applications/{applicationId}/timeline", cancellationToken) ?? [];

    public async Task<ApplicationAssessmentResult> AssessAsync(
        Guid applicationId,
        CancellationToken cancellationToken = default)
    {
        return await _apiClient.PostAsync<object, ApplicationAssessmentResult>(
            $"api/applications/{applicationId}/assessment",
            new { },
            cancellationToken)
            ?? throw new InvalidDataException(
                "The assessment API returned an empty response.");
    }

    public async Task<AnalyzeDocumentResponse> AnalyzeDocumentAsync(
        Guid applicationId,
        Guid documentId,
        CancellationToken cancellationToken = default)
    {
        return await _apiClient.PostAsync<object, AnalyzeDocumentResponse>(
            $"api/applications/{applicationId}/documents/{documentId}/analyze",
            new { },
            cancellationToken)
            ?? throw new InvalidDataException(
                "The document analysis API returned an empty response.");
    }

    public async Task ActivateReplacementAsync(
        Guid applicationId,
        Guid documentId,
        CancellationToken cancellationToken = default)
    {
        await _apiClient.PostAsync<object, object>(
            $"api/applications/{applicationId}/documents/{documentId}/activate",
            new { },
            cancellationToken);
    }

    public async Task CancelReplacementAsync(
        Guid applicationId,
        Guid documentId,
        CancellationToken cancellationToken = default)
    {
        await _apiClient.PostAsync<object, object>(
            $"api/applications/{applicationId}/documents/{documentId}/cancel-replacement",
            new { },
            cancellationToken);
    }

    public async Task ResubmitAsync(Guid applicationId, CancellationToken cancellationToken = default)
    {
        await _apiClient.PostAsync<object, object>($"api/applications/{applicationId}/resubmit", new { }, cancellationToken);
        _cachedApplications = null;
    }

    public async Task AddCommentAsync(Guid applicationId, string comment, CancellationToken cancellationToken = default)
        => await _apiClient.PostAsync<object, object>($"api/applications/{applicationId}/comments", new { comment }, cancellationToken);

    public async Task<byte[]> DownloadDocumentAsync(
        Guid applicationId,
        Guid documentId,
        CancellationToken cancellationToken = default)
    {
        return await _apiClient.DownloadAsync(
            $"api/applications/{applicationId}/documents/{documentId}/download",
            cancellationToken)
            ?? throw new InvalidDataException(
                "The document download API returned an empty response.");
    }
}
