using System.Text.Json;
using System.Text.Json.Serialization;

namespace MiddleCsharp.Events.Application.DTOs;

/// <summary>
/// Event dates are UTC instants. A value with a <c>Z</c> suffix or an explicit offset
/// is converted to UTC, and a value without an offset is treated as UTC, so the
/// "event has already started" rule does not depend on the server time zone.
/// </summary>
public sealed class UtcDateTimeJsonConverter : JsonConverter<DateTime>
{
    public override DateTime Read(
        ref Utf8JsonReader reader,
        Type typeToConvert,
        JsonSerializerOptions options)
    {
        if (!reader.TryGetDateTime(out var value))
        {
            throw new JsonException("Expected an ISO 8601 date time.");
        }

        return value.Kind switch
        {
            DateTimeKind.Utc => value,
            DateTimeKind.Local => value.ToUniversalTime(),
            _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
        };
    }

    public override void Write(
        Utf8JsonWriter writer,
        DateTime value,
        JsonSerializerOptions options) =>
        writer.WriteStringValue(value);
}