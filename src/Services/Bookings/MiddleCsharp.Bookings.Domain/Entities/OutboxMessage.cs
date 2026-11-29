namespace MiddleCsharp.Bookings.Domain.Entities;

/// <summary>
/// A Kafka message queued in the transactional outbox. The row is inserted in the same
/// database transaction as the booking change, so a booking can never commit its state
/// without the matching integration event being queued for publishing.
/// </summary>
public sealed class OutboxMessage
{
    public const int TopicMaxLength = 200;
    public const int KeyMaxLength = 100;

    public long Id { get; private set; }
    public string Topic { get; private set; } = null!;
    public string Key { get; private set; } = null!;
    public string Payload { get; private set; } = null!;
    public DateTime CreatedAt { get; private set; }
    public DateTime? PublishedAt { get; private set; }

    private OutboxMessage()
    {
    }

    public static OutboxMessage Create(
        string topic,
        string key,
        string payload,
        DateTime createdAt)
    {
        if (string.IsNullOrWhiteSpace(topic))
        {
            throw new ArgumentException("Topic is required.", nameof(topic));
        }

        if (topic.Length > TopicMaxLength)
        {
            throw new ArgumentException(
                $"Topic must be at most {TopicMaxLength} characters long.",
                nameof(topic));
        }

        if (string.IsNullOrWhiteSpace(key))
        {
            throw new ArgumentException("Key is required.", nameof(key));
        }

        if (key.Length > KeyMaxLength)
        {
            throw new ArgumentException(
                $"Key must be at most {KeyMaxLength} characters long.",
                nameof(key));
        }

        if (string.IsNullOrWhiteSpace(payload))
        {
            throw new ArgumentException("Payload is required.", nameof(payload));
        }

        if (createdAt == default)
        {
            throw new ArgumentException("CreatedAt is required.", nameof(createdAt));
        }

        return new OutboxMessage
        {
            Topic = topic,
            Key = key,
            Payload = payload,
            CreatedAt = createdAt
        };
    }

    public void MarkPublished(DateTime publishedAt)
    {
        if (PublishedAt is not null)
        {
            throw new InvalidOperationException($"Outbox message {Id} is already published.");
        }

        if (publishedAt == default)
        {
            throw new ArgumentException("PublishedAt is required.", nameof(publishedAt));
        }

        PublishedAt = publishedAt;
    }
}
