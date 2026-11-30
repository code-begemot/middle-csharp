using MiddleCsharp.Contracts;

namespace MiddleCsharp.Contracts.Tests;

public class KafkaTopicsTests
{
    [Fact]
    public void TopicNames_AreStable()
    {
        Assert.Equal("booking-confirmed", KafkaTopics.BookingConfirmed);
        Assert.Equal("booking-cancelled", KafkaTopics.BookingCancelled);
    }
}
