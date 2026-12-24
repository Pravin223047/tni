using Microsoft.AspNetCore.Mvc;

namespace TNI.API.Validation;

public static class ApiValidationResponseFactory
{
    public static IActionResult Create(ActionContext context)
    {
        var entries = context.ModelState
            .Where(entry => entry.Value?.Errors.Count > 0)
            .ToArray();
        var hasJsonPathError = entries.Any(entry =>
            entry.Key.StartsWith("$.", StringComparison.Ordinal));
        var errors = new Dictionary<string, List<string>>(
            StringComparer.OrdinalIgnoreCase);

        foreach (var entry in entries)
        {
            if (hasJsonPathError
                && string.Equals(entry.Key, "command", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var key = NormalizeKey(entry.Key);
            if (!errors.TryGetValue(key, out var messages))
            {
                messages = [];
                errors[key] = messages;
            }

            foreach (var modelError in entry.Value!.Errors)
            {
                messages.Add(FormatMessage(entry.Key, modelError.ErrorMessage));
            }
        }

        var problem = new ValidationProblemDetails(
            errors.ToDictionary(
                error => error.Key,
                error => error.Value.ToArray()))
        {
            Status = StatusCodes.Status400BadRequest,
            Title = "Request validation failed.",
            Detail = "Correct the fields listed in 'errors' and try again.",
            Instance = context.HttpContext.Request.Path
        };
        problem.Extensions["traceId"] = context.HttpContext.TraceIdentifier;

        return new BadRequestObjectResult(problem);
    }

    private static string NormalizeKey(string key)
    {
        if (key.StartsWith("$.", StringComparison.Ordinal))
        {
            return key[2..];
        }

        if (string.Equals(key, "command", StringComparison.OrdinalIgnoreCase))
        {
            return "body";
        }

        return string.IsNullOrWhiteSpace(key) ? "body" : key;
    }

    private static string FormatMessage(string key, string message)
    {
        if (key.StartsWith("$.", StringComparison.Ordinal))
        {
            var property = NormalizeKey(key);
            if (property.EndsWith("Date", StringComparison.OrdinalIgnoreCase))
            {
                return "Enter a valid date in yyyy-MM-dd format (for example, 2026-12-10).";
            }

            return "Invalid value. Check the expected JSON type for this field.";
        }

        if (string.Equals(key, "command", StringComparison.OrdinalIgnoreCase))
        {
            return "A JSON request body is required.";
        }

        return string.IsNullOrWhiteSpace(message)
            ? "The value is invalid."
            : message;
    }
}
}
