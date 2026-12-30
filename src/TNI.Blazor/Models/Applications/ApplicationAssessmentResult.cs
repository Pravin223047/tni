using System.Text.Json;
using System.Text.Json.Serialization;

namespace TNI.Blazor.Models.Applications;

public sealed class ApplicationAssessmentResult
{
    public Guid AssessmentId { get; set; }
    public Guid ApplicationId { get; init; }
    public string ApplicationNumber { get; init; } = string.Empty;
    public string EmployeeId { get; init; } = string.Empty;
    public string CertificationName { get; init; } = string.Empty;
    public int DocumentsAnalyzed { get; init; }
    public int DocumentsMissing { get; init; }
    public bool RequiresManualReview { get; init; }
    public bool IsWithinPolicy { get; init; }
    public decimal? RecommendedPayableAmount { get; init; }
    public PolicyEvaluationResult PolicyEvaluation { get; init; } = new();
    public IReadOnlyList<AssessmentFinding> Findings { get; init; } = [];
}

public sealed class PolicyEvaluationResult
{
    public bool IsWithinPolicy { get; init; }
    public bool RequiresManualReview { get; init; }
    public decimal? IndividualCost { get; init; }
    public int? RetentionPeriodMonths { get; init; }
    public string? RetentionDecision { get; init; }
    public IReadOnlyList<AssessmentFinding> Findings { get; init; } = [];
}

public sealed class AssessmentFinding
{
    public string Code { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string Category { get; init; } = string.Empty;
    public string Rule { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public string Message { get; init; } = string.Empty;
    public Guid? DocumentId { get; init; }
    public string DisplayTitle => !string.IsNullOrWhiteSpace(Category) ? Category :
        !string.IsNullOrWhiteSpace(Rule) ? Rule : Title;
    public string DisplayMessage => !string.IsNullOrWhiteSpace(Message) ? Message : Description;
    public AssessmentFindingSeverity Severity { get; init; }
}

/// <summary>
/// Mirrors the API assessment severity enum. JsonStringEnumConverter accepts both
/// canonical string values and legacy numeric values.
/// </summary>
[JsonConverter(typeof(AssessmentFindingSeverityJsonConverter))]
public enum AssessmentFindingSeverity
{
    Information = 1,
    Warning = 2,
    RequiresReview = 3,
    NonCompliance = 4
}

public sealed class AssessmentFindingSeverityJsonConverter : JsonConverter<AssessmentFindingSeverity>
{
    public override AssessmentFindingSeverity Read(
        ref Utf8JsonReader reader,
        Type typeToConvert,
        JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Number && reader.TryGetInt32(out var numeric) &&
            Enum.IsDefined(typeof(AssessmentFindingSeverity), numeric))
        {
            return (AssessmentFindingSeverity)numeric;
        }

        if (reader.TokenType == JsonTokenType.String &&
            Enum.TryParse<AssessmentFindingSeverity>(reader.GetString(), ignoreCase: true, out var parsed))
        {
            return parsed;
        }

        throw new JsonException("Invalid assessment finding severity.");
    }

    public override void Write(
        Utf8JsonWriter writer,
        AssessmentFindingSeverity value,
        JsonSerializerOptions options)
    {
        writer.WriteStringValue(JsonNamingPolicy.CamelCase.ConvertName(value.ToString()));
    }
}
