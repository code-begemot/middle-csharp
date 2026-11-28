namespace MiddleCsharp.Domain.Exceptions;

public sealed class EventAlreadyStartedException : Exception
{
    public EventAlreadyStartedException(Guid eventId, DateTime startAt)
        : base($"Event '{eventId}' has already started at {startAt:O}.")
    {
        EventId = eventId;
        StartAt = startAt;
    }

    public Guid EventId { get; }

    public DateTime StartAt { get; }
}
