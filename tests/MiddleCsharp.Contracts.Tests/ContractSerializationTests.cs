using System.Text.Json;
using MiddleCsharp.Contracts;

namespace MiddleCsharp.Contracts.Tests;

public class ContractSerializationTests
{
    private static readonly DateTime Timestamp = new(2025, 1, 10, 10, 0, 5, DateTimeKind.Utc);

    [Fact]
    public void BookingConfirmed_RoundTripsThroughSharedJsonOptions()
    {
        // Arrange
        var message = new BookingConfirmed(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            1,
            Timestamp);

        // Act
        var json = JsonSerializer.Serialize(message, KafkaJson.Options);
        var restored = JsonSerializer.Deserialize<BookingConfirmed>(json, KafkaJson.Options);

        // Assert
        Assert.Equal(message, restored);
        Assert.Contains("\"bookingId\"", json, StringComparison.Ordinal);
        Assert.Contains("\"eventId\"", json, StringComparison.Ordinal);
        Assert.Contains("\"confirmedAt\"", json, StringComparison.Ordinal);
    }

    [Fact]
    public void BookingCancelled_RoundTripsThroughSharedJsonOptions()
    {
        // Arrange
        var message = new BookingCancelled(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            1,
            Timestamp);

        // Act
        var json = JsonSerializer.Serialize(message, KafkaJson.Options);
        var restored = JsonSerializer.Deserialize<BookingCancelled>(json, KafkaJson.Options);

        // Assert
        Assert.Equal(message, restored);
        Assert.Contains("\"bookingId\"", json, StringComparison.Ordinal);
        Assert.Contains("\"cancelledAt\"", json, StringComparison.Ordinal);
    }
}
