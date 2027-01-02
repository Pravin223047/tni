using TNI.Blazor.Services.Authentication;

namespace TNI.Blazor.Services.Ai;

public sealed class ProfessionalRewriteService(AuthenticatedApiClient api)
{
    private sealed record RewriteRequest(string Text, string Context);
    private sealed record RewriteResponse(string RewrittenText);

    public async Task<string> RewriteAsync(
        string text,
        string context,
        CancellationToken cancellationToken = default)
    {
        var response = await api.PostAsync<RewriteRequest, RewriteResponse>(
            "/api/ai/rewrite-professional",
            new RewriteRequest(text, context),
            cancellationToken);
        if (string.IsNullOrWhiteSpace(response?.RewrittenText))
        {
            throw new InvalidOperationException(
                "AI rewrite returned no text. Your original text has not been changed.");
        }

        return response.RewrittenText.Trim();
    }
}
