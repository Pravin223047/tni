using System.Text.Json;
using System.Text.Json.Serialization;

namespace TNI.Application.Features.Assessment.Models;

/// <summary>
/// Canonical assessment JSON contract shared by persistence, API and report/status readers.
/// Enum values are written as camelCase strings. JsonStringEnumConverter also accepts
/// legacy numeric enum values, preserving compatibility with assessments stored before this contract.
/// </summary>
public static class AssessmentJsonSerializerOptions
{
    public static JsonSerializerOptions Create()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: true));
        return options;
    }
}
