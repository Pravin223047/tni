namespace TNI.Blazor.Services.Notifications;

public enum ToastType { Success, Error, Warning, Info, Validation }

public sealed record ToastMessage(
    Guid Id,
    ToastType Type,
    string Title,
    string Message,
    IReadOnlyList<string>? Items = null);

/// <summary>App-wide toast notifications. Scoped per circuit; rendered once in Routes.</summary>
public sealed class ToastService
{
    private readonly List<ToastMessage> _toasts = [];
    public IReadOnlyList<ToastMessage> Toasts => _toasts;
    public event Action? Changed;

    public void Show(ToastType type, string message, string? title = null, IReadOnlyList<string>? items = null)
    {
        if (string.IsNullOrWhiteSpace(message)) return;
        // Replace an identical visible toast instead of dropping the new one:
        // dropping it made a repeated Next click look silent, because the
        // earlier toast had already been seen or was about to expire.
        _toasts.RemoveAll(t => t.Type == type && t.Message == message &&
            (t.Items ?? []).SequenceEqual(items ?? []));
        var cleanItems = items?
            .Select(item => item.Trim())
            .Where(item => item.Length > 0)
            .ToArray();
        _toasts.Add(new ToastMessage(
            Guid.NewGuid(), type, title ?? DefaultTitle(type), message.Trim(),
            cleanItems is { Length: > 0 } ? cleanItems : null));
        if (_toasts.Count > 5) _toasts.RemoveAt(0);
        Changed?.Invoke();
    }

    public void Success(string message, string? title = null) => Show(ToastType.Success, message, title);
    public void Error(string message, string? title = null) => Show(ToastType.Error, message, title);
    public void Warning(string message, string? title = null) => Show(ToastType.Warning, message, title);
    public void Info(string message, string? title = null) => Show(ToastType.Info, message, title);
    public void Validation(string message, string? title = null) => Show(ToastType.Validation, message, title);

    public void ValidationItems(IReadOnlyList<string> items, string? title = null) =>
        Show(ToastType.Validation, "Please fix the following:", title, items);

    public void Dismiss(Guid id)
    {
        if (_toasts.RemoveAll(t => t.Id == id) > 0) Changed?.Invoke();
    }

    private static string DefaultTitle(ToastType type) => type switch
    {
        ToastType.Success => "Success",
        ToastType.Error => "Something went wrong",
        ToastType.Warning => "Please check",
        ToastType.Validation => "Validation",
        _ => "Information"
    };
}
