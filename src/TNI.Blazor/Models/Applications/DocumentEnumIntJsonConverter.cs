using System.Text.Json;
using System.Text.Json.Serialization;
using TNI.Domain.Enums;

namespace TNI.Blazor.Models.Applications;

/// <summary>Accepts the API's camel-case enum strings and legacy numeric values for int-based UI contracts.</summary>
public sealed class DocumentTypeIntJsonConverter : JsonConverter<int>
{
    public override int Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Number && reader.TryGetInt32(out var number)) return number;
        if (reader.TokenType == JsonTokenType.String && Enum.TryParse<TniDocumentType>(reader.GetString(), true, out var value)) return (int)value;
        throw new JsonException("Document type must be a recognized enum name or integer.");
    }

    public override void Write(Utf8JsonWriter writer, int value, JsonSerializerOptions options) => writer.WriteNumberValue(value);
}

public sealed class DocumentVerificationStatusIntJsonConverter : JsonConverter<int>
{
    public override int Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Number && reader.TryGetInt32(out var number)) return number;
        if (reader.TokenType == JsonTokenType.String && Enum.TryParse<DocumentVerificationStatus>(reader.GetString(), true, out var value)) return (int)value;
        throw new JsonException("Document verification status must be a recognized enum name or integer.");
    }

    public override void Write(Utf8JsonWriter writer, int value, JsonSerializerOptions options) => writer.WriteNumberValue(value);
}
