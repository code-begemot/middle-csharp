namespace MiddleCsharp.Contracts;

/// <summary>
/// Topic names shared by the publisher and the subscriber. Keep them in one place
/// so a typo cannot silently split the producer and the consumer.
/// </summary>
public static class KafkaTopics
{
    public const string BookingConfirmed = "booking-confirmed";
    public const string BookingCancelled = "booking-cancelled";
    public const string BookingRejected = "booking-rejected";
}
