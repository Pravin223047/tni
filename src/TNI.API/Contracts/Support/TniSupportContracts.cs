namespace TNI.API.Contracts.Support;

public sealed record SupportQuestionRequest(string? Question);

public sealed record SupportChatRequest(
    string? Question,
    string? CurrentPage,
    IReadOnlyList<SupportChatHistoryItem>? History);

public sealed record SupportChatHistoryItem(string Role, string Content);
