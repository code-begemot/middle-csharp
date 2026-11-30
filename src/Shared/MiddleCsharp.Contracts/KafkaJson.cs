using System.Text.Json;

namespace MiddleCsharp.Contracts;

/// <summary>
/// Serializer settings shared by the Kafka publisher and consumer.
/// </summary>
public static class KafkaJson
{
    public static JsonSerializerOptions Options { get; } =
        new(JsonSerializerDefaults.Web);
}
