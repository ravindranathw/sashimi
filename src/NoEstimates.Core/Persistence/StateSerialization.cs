using System.Text.Json;
using System.Text.Json.Serialization;
using NoEstimates.Core.Domain;

namespace NoEstimates.Core.Persistence;

/// <summary>Shared JSON settings for canonical on-disk state: indented, camelCase, enums as strings.</summary>
public static class StateSerialization
{
    public static readonly JsonSerializerOptions Options = Create();

    private static JsonSerializerOptions Create()
    {
        var options = new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        };
        options.Converters.Add(new JsonStringEnumConverter());
        options.Converters.Add(new IssueKeyJsonConverter());
        return options;
    }
}

/// <summary>Serializes <see cref="IssueKey"/> as its canonical <c>PROJ-123</c> string.</summary>
public sealed class IssueKeyJsonConverter : JsonConverter<IssueKey>
{
    public override IssueKey Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var value = reader.GetString();
        return IssueKey.Parse(value ?? throw new JsonException("Issue key cannot be null."));
    }

    public override void Write(Utf8JsonWriter writer, IssueKey value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.Value);
}
