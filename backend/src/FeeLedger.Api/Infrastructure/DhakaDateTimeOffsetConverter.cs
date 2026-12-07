using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using FeeLedger.Api.Domain;

namespace FeeLedger.Api.Infrastructure;

/// <summary>
/// Reads a timestamp sent by a client. With an offset or "Z" it is taken as is; without one
/// (e.g. "2026-12-07T10:30:00") it is read as Bangladesh wall-clock time, never as the server's local time.
/// </summary>
public class DhakaDateTimeOffsetConverter : JsonConverter<DateTimeOffset?>
{
    public override DateTimeOffset? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null) return null;
        if (reader.TokenType != JsonTokenType.String) throw new JsonException("Expected an ISO 8601 date and time.");

        var text = reader.GetString()!.Trim();
        if (text.Length == 0) return null;

        if (!DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsed))
            throw new JsonException("Expected an ISO 8601 date and time.");

        return parsed.Kind switch
        {
            DateTimeKind.Utc => new DateTimeOffset(parsed, TimeSpan.Zero),
            // RoundtripKind marks "+06:00"-style input as Local after converting it; recover the exact instant.
            DateTimeKind.Local => DateTimeOffset.Parse(text, CultureInfo.InvariantCulture),
            _ => new DateTimeOffset(parsed, DhakaTime.Zone.GetUtcOffset(parsed))
        };
    }

    public override void Write(Utf8JsonWriter writer, DateTimeOffset? value, JsonSerializerOptions options)
    {
        if (value is null) writer.WriteNullValue();
        else writer.WriteStringValue(value.Value);
    }
}
